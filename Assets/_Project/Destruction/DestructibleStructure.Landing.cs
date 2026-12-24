using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>Everything about one break by landing. For the readout, debugging and tests.</summary>
    public readonly struct LandingRecord
    {
        public readonly int Number, Chunk, Depth;

        /// <summary>How many parts large cracks split the body into (slice 4d). 1: none.</summary>
        public readonly int Parts;

        public readonly uint Seed;
        public readonly float Speed, Mass;

        /// <summary>The spot among the shapes in the chunk list, like <see cref="HitRecord.LocalPosition"/>.</summary>
        public readonly float3 Point;

        public LandingRecord(int number, in Landing landing, float3 point, int depth, int parts, uint seed, float mass)
        {
            Number = number;
            Chunk = landing.Chunk;
            Point = point;
            Speed = landing.Speed;
            Depth = depth;
            Parts = parts;
            Seed = seed;
            Mass = mass;
        }
    }

    /// <summary>
    /// The part about landing damage (Step 4 slice 4c). When a fallen body touches something with more energy than its
    /// material takes (<see cref="LandingDamage"/>), it breaks at that spot like from a hit. Only the falling body
    /// breaks: the standing structure is never damaged by what lands on it (docs/decisions.md, Revisit list).
    /// Small rubble stays whole however hard it lands (Step 5 slice 5c, <see cref="LandingDamage.StaysWhole"/>).
    /// A big body also splits along a few large cracks (slice 4d, <see cref="LiveChunks.SplitWide"/>).
    ///
    /// Touches are noted during the physics step and carried out in Update, the hardest first, within the same time
    /// per frame as other breaking. The spot is kept among the shapes, so waiting a few frames does not move it.
    /// A landing with large cracks takes three steps, because together they are too much for one frame (slice 4f): the
    /// break where it touches, the large cracks, and working out what still holds together. Until the last step it
    /// moves on as one body.
    ///
    /// Landings depend on Unity's physics, which is not exactly repeatable. So they have their own numbers and seeds
    /// and are not in the hit log: otherwise they would change the seeds of later hits, and with them the standing tower.
    /// </summary>
    public sealed partial class DestructibleStructure
    {
        /// <summary>Stands in for the save seed, so landings do not repeat the patterns of the hits. Any number will do.</summary>
        private const uint LandingSeed = 0x4C414E44u;

        private readonly List<LandingRecord> landings = new List<LandingRecord>();
        private bool anyLanding;       // some sensor has one waiting
        private int landingParts;      // while a landing breaks something: parts for the large cracks, 1 for none. Else 0

        // Large cracks that still have to be made, or are made and still have to split the body. Body is null for none.
        private struct WideCracks
        {
            public FallenBody Body;
            public int Parts;
            public uint Seed;
            public bool Cut;
        }

        private WideCracks wide;

        /// <summary>
        /// One of the two later steps of a landing with large cracks. A hit may have come in between: then the cracks go
        /// through what is left of the body.
        /// </summary>
        private void ContinueWideCracks()
        {
            WideCracks now = wide;
            if (now.Body.Gone)
            {
                wide = default;
                return;
            }
            bool sameBreak = lastBreak.LargeParts > 1;   // else a hit came in between, and the readout shows that one
            if (!now.Cut)
            {
                // The large cracks also go through pieces that this break just made.
                int made = Fallen.SplitWide(now.Body.Number, now.Parts, fracture.GrazeDepth, budgets.SmallestToBreak, now.Seed, splitIds);
                AddWaiting(splitIds, Chunk.NoParent);
                wide.Cut = true;
                if (!sameBreak) return;
                lastBreak.PieceCount += made;
                lastBreak.BrokenCount += splitIds.Length;
                return;
            }
            wide = default;
            landingParts = now.Parts;
            int bodiesNow = Split(now.Body);
            landingParts = 0;
            if (sameBreak) lastBreak.BodiesNow = bodiesNow;
        }

        /// <summary>Every break by landing so far, in order.</summary>
        public IReadOnlyList<LandingRecord> Landings => landings;

        private void AddSensor(FallenBody body)
        {
            body.Sensor = body.Rb.gameObject.AddComponent<LandingSensor>();
            body.Sensor.Structure = this;
            body.Sensor.Body = body.Rb;
            body.Sensor.Centre = body.Centre;
            StartPause(body);
        }

        /// <summary>What just broke, or broke off, cannot be broken by landing for a moment.</summary>
        private void StartPause(FallenBody body)
        {
            body.Sensor.Pause = fracture.LandingPauseSeconds;
            body.Sensor.HasLanding = false;
        }

        /// <summary>From the break until the parts are let go: what the body lands on in between does not count.</summary>
        private static void StopLandings(FallenBody body)
        {
            if (body.Sensor == null) return;
            body.Sensor.Pause = float.PositiveInfinity;
            body.Sensor.HasLanding = false;
        }

        /// <summary>Lets every fallen body remember how it moves. Call just before every physics step.</summary>
        private void RememberMotion(float seconds)
        {
            foreach (KeyValuePair<int, FallenBody> b in fallenBodies)
                if (b.Value.Rb != null) b.Value.Sensor.Remember(seconds);
        }

        /// <summary>A fallen body touched something new. Notes it if that was hard enough to break the body.</summary>
        internal void Touched(LandingSensor sensor, Collision collision)
        {
            if (sensor.Pause > 0f || material == null || material.Indestructible || Fallen == null) return;
            if (LandingDamage.StaysWhole(sensor.Body.mass / material.Density, fracture)) return;
            Rigidbody other = collision.rigidbody;
            LandingSensor otherSensor = null;
            if (other != null) other.TryGetComponent(out otherSensor);

            // The spot that came down fastest. The normal points away from the other surface.
            float speed = 0f;
            Vector3 point = default;
            Collider part = null;
            for (int i = 0; i < collision.contactCount; i++)
            {
                ContactPoint contact = collision.GetContact(i);
                Vector3 toward = sensor.VelocityAt(contact.point);
                if (otherSensor != null) toward -= otherSensor.VelocityAt(contact.point);
                float into = -Vector3.Dot(toward, contact.normal);
                if (into <= speed) continue;
                speed = into;
                point = contact.point;
                part = contact.thisCollider;
            }
            if (speed <= LandingDamage.SafeSpeed(material.Strength, material.Density)) return;
            if (part == null || !part.TryGetComponent(out ImpactTarget target)) return;

            // What lies still rests on something, so it gives no more way than the ground.
            bool ground = other == null || other.isKinematic ||
                          otherSensor != null && otherSensor.VelocityAt(point).magnitude < fracture.LyingStillSpeed;
            double energy = LandingDamage.Energy(sensor.Body.mass, ground ? double.PositiveInfinity : other.mass, speed);
            if (energy <= material.Strength * (sensor.Body.mass / material.Density)) return;
            if (sensor.HasLanding && energy <= sensor.Hardest.Energy) return;
            sensor.HasLanding = true;
            sensor.Hardest = new Landing { Chunk = target.SlabId, Point = sensor.AmongShapes(point), Energy = energy, Speed = speed };
            anyLanding = true;
        }

        /// <summary>
        /// Carries out the hardest landing that waits. Returns false when there is none, when a break is still being built,
        /// or when this frame's time is used up.
        /// </summary>
        private bool BreakNextLanding(int frame)
        {
            if (!anyLanding || IsBuilding || frame == workFrame && workMilliseconds >= fracture.BuildMillisecondsPerFrame) return false;
            FallenBody body = null;
            foreach (KeyValuePair<int, FallenBody> b in fallenBodies)
                if (b.Value.Sensor.HasLanding && (body == null || b.Value.Sensor.Hardest.Energy > body.Sensor.Hardest.Energy)) body = b.Value;
            anyLanding = body != null;
            if (body == null) return false;

            Landing landing = body.Sensor.Hardest;
            body.Sensor.HasLanding = false;
            int index = Fallen.IndexOf(landing.Chunk);
            if (index < 0 || body.Chunks.Count == 1 && Fallen[index].Level != ChunkLevel.Slab &&
                Fallen.SizeOf(index) < budgets.SmallestToBreak) return true;   // too small, look at the next one

            float mass = body.Rb.mass;
            int depth = LandingDamage.DepthFor(landing.Energy, mass / material.Density, material.Strength, fracture);
            int parts = LandingDamage.PartsFor(landing.Energy, mass / material.Density, material.Strength, fracture);
            uint seed = HitSeed.For(LandingSeed, landings.Count);
            var point = (float3)SpreadFracture.ClosestPoint(Fallen.Shapes, index, (float3)landing.Point);
            // The power tier that breaks this material this deep.
            landingParts = parts;
            try
            {
                if (!TryBreak(landing.Chunk, point, material.HardnessTier + depth - 1, seed, out _)) return true;
            }
            finally
            {
                landingParts = 0;
            }
            lastBreak.LandingDepth = depth;
            lastBreak.LargeParts = parts;
            landings.Add(new LandingRecord(landings.Count, landing, point, depth, parts, seed, mass));
            return true;
        }
    }
}
