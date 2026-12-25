using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Unascended.Destruction;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug = UnityEngine.Debug;

namespace Unascended.Magic
{
    /// <summary>
    /// The baseline test's player caster (docs/design/baseline-test.md, Step 2).
    /// Slice 1: the scroll wheel sets power through the BaselineControls file.
    /// Slice 2b: a placeholder flux bar (lower left) that refills over time, and debug keys:
    /// [ and ] step mastery, R refills flux. Power is capped by the lower of mastery and the
    /// flux bar's capacity.
    /// Slice 3a: left click starts a cast (only if the whole cost fits and no cast is growing).
    /// Flux drains smoothly over the cast time, the bar does not refill meanwhile, and the readout
    /// shows "Casting 45%". The rules live in BaselineCasterState.
    /// Slice 3b: during the cast an icicle grows from nothing to full size, its back end 2 m in front
    /// of the camera along the cursor's line, tip pointing where the cursor points. When the cast
    /// finishes it flies that way at 40 m/s and disappears after 3 s (values in the Icicle data
    /// file). Drawing is in IcicleProjectiles.
    /// Slice 4a: the icicle stops where its tip meets a slab or the floor, and a small yellow cube
    /// marks the spot (at most 50, oldest reused; DebugMarkers). A floor hit prints
    /// "floor hit (not recorded)".
    /// Slice 4b: each slab hit is added to a list in memory (HitLog) with its number, power, tier,
    /// seed and place, and the readout shows the last one. Floor hits are not recorded.
    /// Step 3 slice 3b: a slab hit also breaks the slab into pieces (DestructibleStructure), and the
    /// readout shows the last break: how many pieces, how long it took, and the tower's chunk count.
    /// Step 4 slice 4a2: debug key B cuts the tower's base with real tier 4 hits, without icicles (BaseCut).
    /// Step 5 slice 5a: the readout counts the debris, a few times per second.
    /// Step 6 slice 6a: K saves what stands of the tower to a file, L replaces the tower with the saved one.
    /// Slice 6c: for debugging, the hit records go in a second file beside it (HitFile). Loading never needs it.
    /// Slice 6d: a missing, damaged or wrong save gives a message, and the tower stays (SaveFile).
    /// Test-only placeholder, drawn with Unity's simple debug GUI (IMGUI), not real UI.
    /// </summary>
    public sealed class BaselineCaster : MonoBehaviour
    {
        public const string ActionMapName = "Baseline";
        public const string PowerActionName = "Power";
        public const string CastActionName = "Cast";
        public const string MasteryDownActionName = "MasteryDown";
        public const string MasteryUpActionName = "MasteryUp";
        public const string RefillFluxActionName = "RefillFlux";
        public const string AimActionName = "Aim";
        public const string CutBaseActionName = "CutBase";
        public const string SaveActionName = "Save";
        public const string LoadActionName = "Load";

        [Tooltip("The baseline controls file (Assets/_Project/Core/BaselineControls.inputactions).")]
        [SerializeField] private InputActionAsset controls;

        [Tooltip("Caster settings (Data/Caster/BaselineCaster.asset).")]
        [SerializeField] private BaselineCasterData caster;

        [Tooltip("Power tier table (Data/Tiers/PowerTiers.asset).")]
        [SerializeField] private PowerTierTable tiers;

        [Tooltip("The spell whose flux cost a click spends (Data/Spells/Icicle.asset).")]
        [SerializeField] private IcicleSpellData spell;

        [Tooltip("Render material for the icicle (Art/Materials/IcicleIce: pale ice blue with a soft glow).")]
        [SerializeField] private Material icicleMaterial;

        [Tooltip("Render material for the hit markers (Art/Materials/DebugMarker: plain bright yellow).")]
        [SerializeField] private Material markerMaterial;

        [Tooltip("Placeholder save, for the save seed (Data/Saves/BaselineSave.asset).")]
        [SerializeField] private BaselineSaveData save;

        /// <summary>Console line for a floor hit (owner decision: floor hits make no hit record).</summary>
        public const string FloorHitMessage = "floor hit (not recorded)";

        private BaselineCasterState state;
        private IcicleProjectiles icicles;
        private DebugMarkers markers;
        private DissolveEffect dissolving;
        private HitLog hits;
        private BreakResult lastBreak;
        private DestructibleStructure lastBroken;
        private Camera aimCamera;
        private InputAction aimAction;
        private InputActionMap actionMap;
        private InputAction powerAction;
        private InputAction castAction;
        private InputAction masteryDownAction;
        private InputAction masteryUpAction;
        private InputAction refillAction;
        private InputAction cutBaseAction;
        private InputAction saveAction;
        private InputAction loadAction;
        private BaseCut baseCut;
        private string saveLine = "Save: none this time";
        private bool saveWaiting, loadWaiting;   // until the break is built, and until that save is written
        private StructureSnapshot nextSave;       // copied while the save before was still being written, or null
        private HitRecord[] nextSaveHits;
        private string nextSavePath;
        private double copyMilliseconds, nextCopyMilliseconds;   // what the save being written and the next one cost their frame

        /// <summary>Seconds between looks at the debris: the numbers change too fast to read, and new text costs memory.</summary>
        private const float DebrisLookSeconds = 0.25f;

        private DestructibleStructure structure;
        private DebrisCount debris;
        private int mostBodies;
        private double baseShareNeeded;
        private float untilDebrisLook;

        private string readout = "";
        private int shownCastPercent = -1;
        private string fluxLabel = "";
        private int shownFluxWhole = -1;
        private GUIStyle readoutStyle;
        private GUIStyle fluxLabelStyle;

        /// <summary>The save file. Tests use another one, so they never touch the player's.</summary>
        public string SavePath { get; set; }

        /// <summary>Debug setting from the save data file: keep the hit records in a file beside the save. Tests change it.</summary>
        public bool UseHitFile { get; set; }

        /// <summary>Writes the saves on another thread (Step 6 slice 6f). Public for tests.</summary>
        public BackgroundSave Saver { get; } = new BackgroundSave();

        /// <summary>From K until the save is written, also while it waits for a break.</summary>
        public bool IsSaving => saveWaiting || nextSave != null || Saver.IsRunning;

        /// <summary>The most recent hits. A new list after loading, which goes on with the save's seed and hit number.</summary>
        public HitLog Hits => hits;

        /// <summary>Current power. 0 before the scene starts.</summary>
        public float Power => state != null ? state.Power : 0f;

        /// <summary>Power tier for the current power (1 to the table's tier count).</summary>
        public int Tier => tiers != null ? tiers.TierForPower(Power) : 0;

        private void Awake()
        {
            if (controls == null || caster == null || tiers == null || spell == null || icicleMaterial == null ||
                markerMaterial == null || save == null)
            {
                Debug.LogError($"{nameof(BaselineCaster)} on '{name}' is missing a link " +
                               "(Controls, Caster, Tiers, Spell, Icicle Material, Marker Material or Save). It is turned off.", this);
                enabled = false;
                return;
            }
            aimCamera = Camera.main;
            if (aimCamera == null)
            {
                Debug.LogError($"{nameof(BaselineCaster)}: no camera tagged MainCamera to aim from. It is turned off.", this);
                enabled = false;
                return;
            }

            actionMap = controls.FindActionMap(ActionMapName, throwIfNotFound: true);
            powerAction = actionMap.FindAction(PowerActionName, throwIfNotFound: true);
            castAction = actionMap.FindAction(CastActionName, throwIfNotFound: true);
            masteryDownAction = actionMap.FindAction(MasteryDownActionName, throwIfNotFound: true);
            masteryUpAction = actionMap.FindAction(MasteryUpActionName, throwIfNotFound: true);
            refillAction = actionMap.FindAction(RefillFluxActionName, throwIfNotFound: true);
            aimAction = actionMap.FindAction(AimActionName, throwIfNotFound: true);
            cutBaseAction = actionMap.FindAction(CutBaseActionName, throwIfNotFound: true);
            saveAction = actionMap.FindAction(SaveActionName, throwIfNotFound: true);
            loadAction = actionMap.FindAction(LoadActionName, throwIfNotFound: true);
            SavePath = SaveFile.DefaultPath;
            baseCut = new BaseCut(caster);
            state = new BaselineCasterState(caster, spell);
            icicles = new IcicleProjectiles(spell, icicleMaterial, transform);
            markers = new DebugMarkers(caster.HitMarkerSize, caster.HitMarkerMaxCount, markerMaterial, transform);
            dissolving = new DissolveEffect("Dissolving stone", spell.DissolveLook, transform);
            dissolving.WarmUp();
            UseHitFile = save.UsesHitFile;
            hits = new HitLog(save.SaveSeed, 0, save.MostHits);
            RefreshReadout();
        }

        private void OnEnable() => actionMap?.Enable();

        private void OnDisable() => actionMap?.Disable();

        private void OnDestroy()
        {
            // A save that has begun is finished before the game closes.
            loadWaiting = false;
            FinishSaving();
            icicles?.Dispose();
            markers?.Dispose();
            dissolving?.Dispose();
        }

        private void Update()
        {
            if (Saver.TryTakeResult(out BackgroundSaveResult written)) SaveIsWritten(written);

            // Before this frame's hits, or quick shots could keep a waiting save waiting.
            if (saveWaiting) SaveTower();

            // Refill when idle, drain while casting. True on the frame the cast finishes.
            bool castFinished = state.Tick(Time.deltaTime);

            // Move the icicles already flying first, so one fired this frame starts at its spawn point.
            // An icicle that hit something this frame is already gone; mark where it hit.
            bool changed = false;
            icicles.Tick(Time.deltaTime);
            for (int i = 0; i < icicles.Impacts.Count; i++)
            {
                IcicleImpact impact = icicles.Impacts[i];
                if (impact.IsFloor) Debug.Log(FloorHitMessage, this);
                changed |= ApplyHit(impact.Target, impact.Power, impact.Point, impact.Direction, out _);
            }

            if (cutBaseAction.WasPressedThisFrame()) baseCut.Start(FindAnyObjectByType<DestructibleStructure>());
            if (baseCut.TryNextShot(Time.deltaTime, out RaycastHit cut, out Vector3 cutDirection))
            {
                changed |= ApplyHit(cut.collider.GetComponent<ImpactTarget>(), BaseCut.Power, cut.point, cutDirection, out BreakResult broke);
                baseCut.Report(broke);
            }

            if (saveAction.WasPressedThisFrame()) SaveTower();
            if (loadAction.WasPressedThisFrame()) LoadTower();

            // The break times grow for a few frames, while pieces are still being made.
            if (lastBroken != null && lastBroken.LastBreak.Milliseconds != lastBreak.Milliseconds)
            {
                lastBreak = lastBroken.LastBreak;
                changed = true;
            }

            // Aim follows the cursor while the icicle grows; it fires where the cursor points when done.
            Ray aim = aimCamera.ScreenPointToRay(aimAction.ReadValue<Vector2>());
            if (castFinished) icicles.Fire(aim, spell.LengthForPower(state.CastPower), state.CastPower);

            if (masteryDownAction.WasPressedThisFrame()) changed |= state.StepMastery(-1);
            if (masteryUpAction.WasPressedThisFrame()) changed |= state.StepMastery(+1);
            if (refillAction.WasPressedThisFrame()) state.RefillToFull();

            // Scroll is a "delta" control: this is how far the wheel moved since last frame.
            if (state.Selector.AddScroll(powerAction.ReadValue<float>()) != 0) changed = true;

            // A click while casting, or with less flux than the whole cost, does nothing.
            if (castAction.WasPressedThisFrame()) state.TryStartCast();

            // Grows from nothing (progress 0) to the full length for the power fixed at the click.
            if (state.IsCasting)
                icicles.ShowGrowing(aim, IcicleMesher.LengthWhileGrowing(
                    spell.LengthForPower(state.CastPower), state.CastProgress));
            else
                icicles.HideGrowing();

            changed |= LookAtDebris(Time.unscaledDeltaTime);

            // The cast line changes during a cast; rebuild text only when the whole percent changes.
            if (CastPercent(state) != shownCastPercent) changed = true;

            if (changed) RefreshReadout();
        }

        /// <summary>
        /// Saves what stands of the tower and the hit counters. Only copying the chunks happens now; the text and the disk are done
        /// on another thread (slice 6f), so the tower can go on breaking. The save before becomes the backup. While a break is
        /// still being built it waits, usually a few frames, and saves the tower as it is then.
        /// </summary>
        public void SaveTower()
        {
            var spawner = FindAnyObjectByType<TowerSpawner>();
            if (spawner == null || spawner.Structure == null) return;
            if (spawner.Structure.IsBuilding)
            {
                if (saveWaiting) return;
                saveWaiting = true;
                saveLine = "Saving when the break is finished...";
                RefreshReadout();
                return;
            }
            saveWaiting = false;
            var watch = Stopwatch.StartNew();
            // While another save is being written, this one is next. If there was a next one already, this newer one replaces it.
            nextSave = spawner.TakeSnapshot(hits);
            nextSaveHits = UseHitFile ? hits.Hits.ToArray() : null;
            nextSavePath = SavePath;
            nextCopyMilliseconds = watch.Elapsed.TotalMilliseconds;
            StartNextSave();
            saveLine = "Saving...";
            RefreshReadout();
        }

        private void StartNextSave()
        {
            if (nextSave == null || Saver.IsRunning) return;
            Saver.Start(nextSavePath, nextSave, nextSaveHits);
            copyMilliseconds = nextCopyMilliseconds;
            nextSave = null;
            nextSaveHits = null;
        }

        /// <summary>Says how a save went, starts the next one, and loads if L was waiting for the last one.</summary>
        private void SaveIsWritten(in BackgroundSaveResult result)
        {
            if (result.Error != null)
            {
                if (!(result.Error is IOException || result.Error is System.UnauthorizedAccessException)) Debug.LogException(result.Error, this);
                // Without a newer save to come, an older tower than the one just saved would appear.
                if (nextSave == null && !saveWaiting) loadWaiting = false;
                ShowSaveProblem("Not saved! The file cannot be written.", $"{result.Error.Message}\n{result.Path}");
            }
            else
            {
                ShowSave(DescribeSave("Saved", result.Chunks, result.Bytes, copyMilliseconds) +
                         string.Format(CultureInfo.InvariantCulture, "   (background {0:0.0} ms)", result.Milliseconds), result.Path);
                if (result.HitFileError != null)
                    Debug.LogWarning($"The tower is saved, but its hit records are not: {result.HitFileError.Message}", this);
            }
            StartNextSave();
            if (loadWaiting && !IsSaving) LoadTower();
        }

        /// <summary>Holds the game until every save that has begun is written: when it closes, and in tests. A save that still
        /// waits for a break goes on waiting.</summary>
        public void FinishSaving()
        {
            while (Saver.IsRunning)
            {
                Saver.Wait();
                if (Saver.TryTakeResult(out BackgroundSaveResult written)) SaveIsWritten(written);
            }
        }

        /// <summary>
        /// Replaces the tower with the saved one. All debris disappears. Without a good save it only says so and everything stays as
        /// it is; a backup is mentioned but not loaded (owner decision 2026-12-24). While a save is not written yet, it waits for that
        /// one. Without its hit file the tower is the same, and one warning says that the hit list is empty.
        /// </summary>
        public void LoadTower()
        {
            loadWaiting = IsSaving;
            if (loadWaiting) return;
            var spawner = FindAnyObjectByType<TowerSpawner>();
            if (spawner == null) return;
            var watch = Stopwatch.StartNew();
            SaveProblem bad = SaveFile.TryRead(SavePath, spawner.StructureName, out StructureSnapshot snapshot, out string detail);
            if (bad != SaveProblem.None)
            {
                BackupState backup = SaveFile.LookAtBackup(SavePath, spawner.StructureName);
                string more = (detail == null ? "" : detail + "\n") + SavePath;
                if (backup == BackupState.Good && (bad == SaveProblem.Missing || bad == SaveProblem.Damaged))
                    more += "\nThe backup is an earlier save. To use it, make a copy of it with the name of the save:\n" +
                            SaveFile.BackupPathFor(SavePath);
                ShowSaveProblem(SaveFile.Describe(bad, backup), more);
                return;
            }
            spawner.Load(snapshot);
            double milliseconds = watch.Elapsed.TotalMilliseconds;
            HitRecord[] earlier = null;
            if (UseHitFile && !HitFile.TryRead(SavePath, snapshot.nextHit, out earlier, out string problem))
                Debug.LogWarning($"The tower is loaded and complete, but without its old hit records: {problem}. They are only for " +
                                 $"debugging.\n{HitFile.PathFor(SavePath)}", this);
            hits = new HitLog(snapshot.saveSeed, snapshot.nextHit, save.MostHits, earlier);

            // Nothing of the old tower goes on: icicles in the air, markers, a running base cut, the last break.
            icicles.Dispose();
            icicles = new IcicleProjectiles(spell, icicleMaterial, transform);
            markers.Dispose();
            markers = new DebugMarkers(caster.HitMarkerSize, caster.HitMarkerMaxCount, markerMaterial, transform);
            baseCut = new BaseCut(caster);
            lastBroken = null;
            lastBreak = default;
            structure = null;
            untilDebrisLook = 0f;
            ShowSave(DescribeSave("Loaded", spawner.Structure.Live.Count, new FileInfo(SavePath).Length, milliseconds), SavePath);
        }

        /// <summary>On screen and in the Console. A warning, not an error: the game goes on and the tower stays.</summary>
        private void ShowSaveProblem(string message, string detail)
        {
            saveLine = message;
            Debug.LogWarning($"{message.Replace('\n', ' ')}\n{detail}", this);
            RefreshReadout();
        }

        private void ShowSave(string line, string path)
        {
            saveLine = line;
            Debug.Log($"{saveLine}\n{path}", this);
            RefreshReadout();
        }

        /// <summary>The readout's save line, e.g. "Saved 180 chunks   212.4 KB   8.1 ms".</summary>
        public static string DescribeSave(string what, int chunks, long bytes, double milliseconds)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} {1} chunk{2}   {3:0.0} KB   {4:0.0} ms",
                what, chunks, chunks == 1 ? "" : "s", bytes / 1024.0, milliseconds);
        }

        /// <summary>Counts the debris again when it is time. Returns true if the readout must change.</summary>
        private bool LookAtDebris(float seconds)
        {
            untilDebrisLook -= seconds;
            if (untilDebrisLook > 0f) return false;
            untilDebrisLook = DebrisLookSeconds;
            if (structure == null) structure = FindAnyObjectByType<DestructibleStructure>();
            DebrisCount now = structure != null ? structure.CountDebris() : default;
            int most = structure != null ? structure.MostBodies : 0;
            double share = structure != null ? structure.BaseShareNeeded : 0.0;
            if (share == baseShareNeeded && most == mostBodies && now.Bodies == debris.Bodies && now.Moving == debris.Moving && now.Chunks == debris.Chunks) return false;
            debris = now;
            mostBodies = most;
            baseShareNeeded = share;
            return true;
        }

        /// <summary>Marks, records and applies one hit, with the weight and speed of an icicle of this power. Returns true if it was recorded.</summary>
        private bool ApplyHit(ImpactTarget target, float power, Vector3 point, Vector3 direction, out BreakResult broke)
        {
            markers.Show(point);
            bool recorded = DestructibleStructure.ApplyHit(hits, target, power, tiers.TierForPower(power), point, direction,
                out _, out broke, spell.MassForPower(power), spell.FlightSpeed, spell.EvaporationForPower(power));
            if (broke.PieceCount > 0) lastBroken = target.Structure.GetComponent<DestructibleStructure>();
            if (broke.EvaporatedCount > 0) dissolving.Show(lastBroken.Evaporated, lastBroken.EvaporatedPose);
            return recorded;
        }

        private void OnGUI()
        {
            if (state == null) return;
            if (readoutStyle == null)
            {
                readoutStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 20,
                    alignment = TextAnchor.UpperLeft,
                    padding = new RectOffset(12, 12, 8, 8),
                };
                readoutStyle.normal.textColor = Color.white;
                fluxLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 18,
                    alignment = TextAnchor.MiddleCenter,
                };
                fluxLabelStyle.normal.textColor = Color.white;
            }

            GUI.Box(new Rect(10f, 10f, 560f, 418f), readout, readoutStyle);
            DrawFluxBar();
        }

        /// <summary>Plain bar in the lower left: dark background, blue fill, "Flux 62 / 100" on top.</summary>
        private void DrawFluxBar()
        {
            const float width = 300f, height = 28f, margin = 10f;
            var back = new Rect(margin, Screen.height - margin - height, width, height);

            // The label only changes when the whole-number flux changes, so no new text every frame.
            int whole = Mathf.FloorToInt(state.Flux.Current);
            if (whole != shownFluxWhole)
            {
                shownFluxWhole = whole;
                fluxLabel = string.Format(CultureInfo.InvariantCulture, "Flux {0} / {1:0}", whole, state.Flux.Capacity);
            }

            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(back, Texture2D.whiteTexture);
            GUI.color = new Color(0.25f, 0.55f, 1f, 1f);
            GUI.DrawTexture(new Rect(back.x, back.y, width * Mathf.Clamp01(state.Flux.Fraction), height),
                Texture2D.whiteTexture);
            GUI.color = old;
            GUI.Label(back, fluxLabel, fluxLabelStyle);
        }

        private void RefreshReadout()
        {
            shownCastPercent = CastPercent(state);
            readout = Describe(state.Power, tiers.TierForPower(state.Power), tiers.TierCount) + "\n" +
                      DescribeMastery(state.Mastery, state.Cap) + "\n" +
                      DescribeCost(state.CurrentCost, spell.LengthForPower(state.Power)) + "\n" +
                      DescribeCast(shownCastPercent) + "\n" +
                      DescribeLastHit(hits.Hits) + "\n" +
                      DescribeLastBreak(lastBreak) + "\n" +
                      DescribeLoad(baseShareNeeded, lastBreak.GaveWayCount, lastBreak.Pillars, lastBreak.TippedCount) + "\n" +
                      DescribeDebris(debris, mostBodies) +
                      "\n" + saveLine +
                      "\nScroll: power   [ ]: mastery   R: refill   B: cut base\nK: save   L: load";
        }

        /// <summary>The readout's first line, e.g. "Power 0.25 (tier 2 of 4)". Decimal point is always '.'.</summary>
        public static string Describe(float power, int tier, int tierCount)
        {
            return string.Format(CultureInfo.InvariantCulture, "Power {0:0.00}  (tier {1} of {2})",
                power, tier, tierCount);
        }

        /// <summary>The readout's cost line, e.g. "Click cost 40.0 flux   Icicle 10.00 m".</summary>
        public static string DescribeCost(float cost, float icicleLength)
        {
            return string.Format(CultureInfo.InvariantCulture, "Click cost {0:0.0} flux   Icicle {1:0.00} m",
                cost, icicleLength);
        }

        /// <summary>Whole percent of the growing cast (0-100), or -1 when not casting.</summary>
        public static int CastPercent(BaselineCasterState s)
        {
            if (!s.IsCasting) return -1;
            int percent = (int)(s.CastProgress * 100f);
            return percent > 100 ? 100 : percent;
        }

        /// <summary>The readout's cast line: "Casting 45%" for 45, or "Ready" for -1 (not casting).</summary>
        public static string DescribeCast(int castPercent)
        {
            return castPercent < 0
                ? "Ready"
                : string.Format(CultureInfo.InvariantCulture, "Casting {0}%", castPercent);
        }

        /// <summary>
        /// The readout's two last-hit lines: "Last hit #0   chunk 87   tier 3   seed 1667532479", then
        /// where it is relative to the tower. "Last hit: none yet" and a blank line before the first.
        /// </summary>
        public static string DescribeLastHit(IReadOnlyList<HitRecord> hits)
        {
            if (hits.Count == 0) return "Last hit: none yet\n";
            HitRecord h = hits[hits.Count - 1];
            return string.Format(CultureInfo.InvariantCulture,
                "Last hit #{0}   chunk {1}   tier {2}   seed {3}\n   on tower ({4:0.00}, {5:0.00}, {6:0.00})",
                h.Number, h.SlabId, h.Tier, h.Seed, h.LocalPosition.x, h.LocalPosition.y, h.LocalPosition.z);
        }

        /// <summary>
        /// The readout's two break lines: "Last break: 14 pieces from 2 chunks   (192 in tower)", then the time
        /// it took. For something that fell: "(now 9 bodies)". When it broke by landing, it starts with
        /// "Last landing (depth 2):". "Last break: none yet" and a blank line before the first.
        /// </summary>
        public static string DescribeLastBreak(BreakResult b)
        {
            if (b.EvaporatedCount + b.TooSmallCount > 0)
            {
                int dissolved = b.EvaporatedCount + b.TooSmallCount;
                b.EvaporatedCount = b.TooSmallCount = 0;
                return DescribeLastBreak(b) + string.Format(CultureInfo.InvariantCulture, "   {0} dissolved", dissolved);
            }
            if (b.BodiesNow > 0)
                return string.Format(CultureInfo.InvariantCulture,
                    (b.LandingDepth > 0 ? "Last landing (depth " + b.LandingDepth.ToString(CultureInfo.InvariantCulture) +
                        (b.LargeParts > 1 ? ", split in " + b.LargeParts.ToString(CultureInfo.InvariantCulture) : "") + ")" : "Last break") +
                    ": {0} pieces from {1} chunk{2}   (now {3} bod{4})\n   {5:0.0} ms over {6} frame{7}, longest {8:0.0} ms",
                    b.PieceCount, b.BrokenCount, b.BrokenCount == 1 ? "" : "s", b.BodiesNow, b.BodiesNow == 1 ? "y" : "ies",
                    b.Milliseconds, b.Frames, b.Frames == 1 ? "" : "s", b.LongestFrame);
            return b.PieceCount == 0
                ? "Last break: none yet\n"
                : string.Format(CultureInfo.InvariantCulture,
                    "Last break: {0} pieces from {1} chunk{2}   ({3} in tower)\n   {4:0.0} ms over {5} frame{6}, longest {7:0.0} ms   {8} fell",
                    b.PieceCount, b.BrokenCount, b.BrokenCount == 1 ? "" : "s", b.ChunksNow,
                    b.Milliseconds, b.Frames, b.Frames == 1 ? "" : "s", b.LongestFrame, b.FallenCount);
        }

        /// <summary>
        /// The readout's load line: "Load: falls below 40% of the base", and "   gave way: overload (4)" when the last break
        /// overloaded 4 chunks, then a line with what they broke into: "   cracked at 4 spots into 70 pieces, 1 came loose whole".
        /// "gave way: balance" means that a part tips over, because its center of mass is not over what holds it.
        /// The share follows the material's load strength, also when it is changed during Play.
        /// </summary>
        public static string DescribeLoad(double shareNeeded, int gaveWay, PillarBreakResult pillars = default, int tipped = 0)
        {
            if (pillars.Spots + pillars.Whole > 0)
                return DescribeLoad(shareNeeded, gaveWay, tipped: tipped) + string.Format(CultureInfo.InvariantCulture,
                    "\n   cracked at {0} spot{1} into {2} pieces", pillars.Spots, pillars.Spots == 1 ? "" : "s", pillars.Pieces) +
                    (pillars.Whole > 0 ? string.Format(CultureInfo.InvariantCulture, ", {0} came loose whole", pillars.Whole) : "");
            return string.Format(CultureInfo.InvariantCulture, "Load: falls below {0:0}% of the base", 100.0 * shareNeeded) +
                   (gaveWay > 0 ? string.Format(CultureInfo.InvariantCulture, "   gave way: overload ({0})", gaveWay) : "") +
                   (tipped <= 0 ? "" : gaveWay > 0 ? ", balance" : "   gave way: balance");
        }

        /// <summary>The readout's debris line, e.g. "Debris 128 / 300 bodies   (40 moving, 210 chunks)".</summary>
        public static string DescribeDebris(DebrisCount debris, int most)
        {
            return string.Format(CultureInfo.InvariantCulture, "Debris {0} / {1} bodies   ({2} moving, {3} chunk{4})",
                debris.Bodies, most, debris.Moving, debris.Chunks, debris.Chunks == 1 ? "" : "s");
        }

        /// <summary>The readout's mastery line, e.g. "Mastery 1.25  (power cap 1.25)".</summary>
        public static string DescribeMastery(float mastery, float cap)
        {
            return string.Format(CultureInfo.InvariantCulture, "Mastery {0:0.00}  (power cap {1:0.00})", mastery, cap);
        }
    }
}
