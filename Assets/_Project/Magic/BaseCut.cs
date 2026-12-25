using Unascended.Destruction;
using UnityEngine;

namespace Unascended.Magic
{
    /// <summary>
    /// Debug tool (key B, Step 4 slice 4a2): cuts the tower's base with real hits, one at a time around the tower, until
    /// the top comes off. It only picks the shots. The caster applies them like icicle hits, so they are recorded and
    /// break by the same rules.
    ///
    /// No icicle flies: the shots go level toward the tower's middle and look past fallen pieces, which would
    /// otherwise shield the wall. So the same hits always give the same cut, whatever the physics did in between.
    /// </summary>
    public sealed class BaseCut
    {
        /// <summary>Full power, tier 4.</summary>
        public const float Power = 1f;

        private const float StartDistance = 30f;   // from the tower's middle, well outside it

        private readonly BaselineCasterData data;
        private DestructibleStructure tower;
        private int shot;
        private float wait;

        public BaseCut(BaselineCasterData data) => this.data = data;

        public bool IsRunning => tower != null;

        /// <summary>Starts cutting. Does nothing while a cut is running or without a tower.</summary>
        public void Start(DestructibleStructure structure)
        {
            if (IsRunning || structure == null) return;
            tower = structure;
            shot = 0;
            wait = 0f;
        }

        /// <summary>
        /// Call once per frame. Returns true when it is time for a shot and it meets a standing chunk. Waits until the
        /// break before is complete, so the frame rate cannot change what is hit.
        /// </summary>
        public bool TryNextShot(float deltaSeconds, out RaycastHit hit, out Vector3 direction)
        {
            hit = default;
            direction = default;
            if (!IsRunning) return false;
            wait -= deltaSeconds;
            if (tower.IsBuilding) return false;
            // Stop when one group fell that holds more than half of the tower.
            BreakResult last = tower.LastHitBreak;
            if (shot > 0 && 2 * last.LargestFall > last.ChunksNow + last.FallenCount)
            {
                tower = null;
                return false;
            }
            if (wait > 0f) return false;
            wait = data.BaseCutSecondsPerShot;

            // Where there is nothing left to hit, go straight on to the next spot.
            while (shot < data.BaseCutShotsPerRound * data.BaseCutRounds)
            {
                // Each round aims between the shots of the round before.
                float turn = shot / (float)data.BaseCutShotsPerRound + (float)(shot / data.BaseCutShotsPerRound) /
                    (data.BaseCutShotsPerRound * data.BaseCutRounds);
                shot++;
                Vector3 outward = Quaternion.Euler(0f, 360f * turn, 0f) * Vector3.back;
                Transform t = tower.transform;
                direction = t.TransformDirection(-outward);
                Vector3 from = t.TransformPoint(outward * StartDistance + Vector3.up * data.BaseCutHeight);
                if (tower.RaycastStanding(from, direction, 2f * StartDistance, out hit)) return true;
            }
            tower = null;
            return false;
        }
    }
}
