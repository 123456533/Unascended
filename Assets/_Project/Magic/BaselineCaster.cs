using System.Globalization;
using Unascended.Destruction;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Unascended.Magic
{
    /// <summary>
    /// The baseline test's player caster (docs/design/baseline-test.md, Step 2).
    /// Slice 1: reads the scroll wheel through the BaselineControls file, turns it into a power
    /// from 0 to 1 with a PowerSelector, and shows power and power tier in a corner readout.
    /// Casting, flux and mastery come in later slices. Test-only placeholder.
    /// </summary>
    public sealed class BaselineCaster : MonoBehaviour
    {
        public const string ActionMapName = "Baseline";
        public const string PowerActionName = "Power";

        [Tooltip("The baseline controls file (Assets/_Project/Core/BaselineControls.inputactions).")]
        [SerializeField] private InputActionAsset controls;

        [Tooltip("Caster settings (Data/Caster/BaselineCaster.asset).")]
        [SerializeField] private BaselineCasterData caster;

        [Tooltip("Power tier table (Data/Tiers/PowerTiers.asset).")]
        [SerializeField] private PowerTierTable tiers;

        private PowerSelector power;
        private InputActionMap actionMap;
        private InputAction powerAction;
        private string readout = "";
        private GUIStyle readoutStyle;

        /// <summary>Current power from 0 to 1. 0 before the scene starts.</summary>
        public float Power => power != null ? power.Power : 0f;

        /// <summary>Power tier for the current power (1 to the table's tier count).</summary>
        public int Tier => tiers != null ? tiers.TierForPower(Power) : 0;

        private void Awake()
        {
            if (controls == null || caster == null || tiers == null)
            {
                Debug.LogError($"{nameof(BaselineCaster)} on '{name}' is missing a link " +
                               "(Controls, Caster or Tiers). It is turned off.", this);
                enabled = false;
                return;
            }

            actionMap = controls.FindActionMap(ActionMapName, throwIfNotFound: true);
            powerAction = actionMap.FindAction(PowerActionName, throwIfNotFound: true);
            power = new PowerSelector(caster.PowerStepPerNotch, caster.ScrollUnitsPerNotch);
            RefreshReadout();
        }

        private void OnEnable() => actionMap?.Enable();

        private void OnDisable() => actionMap?.Disable();

        private void Update()
        {
            // Scroll is a "delta" control: this is how far the wheel moved since last frame.
            float scroll = powerAction.ReadValue<float>();
            if (power.AddScroll(scroll) != 0)
                RefreshReadout();
        }

        private void OnGUI()
        {
            if (power == null) return;
            if (readoutStyle == null)
            {
                readoutStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 20,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(12, 12, 8, 8),
                };
                readoutStyle.normal.textColor = Color.white;
            }
            GUI.Box(new Rect(10f, 10f, 360f, 64f), readout, readoutStyle);
        }

        private void RefreshReadout()
        {
            readout = Describe(power.Power, tiers.TierForPower(power.Power), tiers.TierCount) +
                      "\nScroll the mouse wheel to change";
        }

        /// <summary>The readout's first line, e.g. "Power 0.25 (tier 2 of 4)". Decimal point is always '.'.</summary>
        public static string Describe(float power, int tier, int tierCount)
        {
            return string.Format(CultureInfo.InvariantCulture, "Power {0:0.00}  (tier {1} of {2})",
                power, tier, tierCount);
        }
    }
}
