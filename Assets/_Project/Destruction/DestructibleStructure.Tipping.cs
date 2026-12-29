using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// Helps what lost its balance to really tip over (owner decision 2026-12-29). Now and then a top of hundreds of tons stayed up
    /// in Unity's physics, though nothing sound held it: 28 of 560 cuts. So while it is slower than a gentle push, it gets that push
    /// toward the side it tips to, for a few seconds. With it, none of 560 stayed up. Meanwhile it is also kept awake (Unity stops
    /// working out bodies that hardly move). That alone hardly helped: 26 of 560.
    ///
    /// It only moves what has let go already. Which chunks let go, and so what stands, does not depend on it.
    /// </summary>
    public sealed partial class DestructibleStructure
    {
        // Something that lost its balance and has not come down yet.
        private struct TippingBody
        {
            public FallenBody Body;
            public Vector3 Way;      // level, in world coordinates
            public float Height;     // of its balance point above what it tips over, metres
            public float Start;      // height of its balance point when it was let go
            public float Seconds;    // since the last push
            public int Pushes;
        }

        private readonly List<TippingBody> tippingBodies = new List<TippingBody>();

        /// <summary>Number of pushes given so far to what lost its balance.</summary>
        public int TipPushes { get; private set; }

        /// <summary>
        /// Notes which way the parts tip that just let go. Call right after <see cref="TakeOutWhatFalls"/>, while the balance check
        /// still knows. Bits that the cracks took off them are left alone.
        /// </summary>
        private void NoteTipping()
        {
            for (int i = 0; i < tipping.Length; i++)
            {
                FallenBody body = Fallen.IndexOf(tipping[i]) >= 0 ? BodyOf(tipping[i]) : null;   // or it cracked
                if (body == null || body.Tips || body.Loose || !(MassOf(body) >= fracture.BalanceLeastVolume * material.Density)) continue;
                TippingPart part = balance.Parts[balance.PartOfTipping[i]];
                body.Tips = true;
                tippingBodies.Add(new TippingBody
                {
                    Body = body, Way = transform.TransformDirection(new Vector3((float)part.Way.x, 0f, (float)part.Way.y)),
                    Height = (float)part.Height, Seconds = float.PositiveInfinity,   // the first push comes at once
                    Start = float.NaN,
                });
            }
        }

        /// <summary>Keeps what tips over awake and pushes it while it is too slow. Call once per physics step.</summary>
        private void PushTipping(float seconds)
        {
            for (int i = tippingBodies.Count - 1; i >= 0; i--)
            {
                TippingBody tip = tippingBodies[i];
                Rigidbody rb = tip.Body.Rb;
                if (rb == null && !tip.Body.Gone && fallenBodies.ContainsKey(tip.Body.Number)) continue;   // not let go yet
                if (rb != null && float.IsNaN(tip.Start)) tip.Start = rb.worldCenterOfMass.y;
                tip.Seconds += seconds;
                bool push = tip.Seconds >= fracture.TipPushAfterSeconds;
                if (rb == null || tip.Body.Gone || tip.Start - rb.worldCenterOfMass.y > fracture.TipDoneDrop ||
                    push && tip.Pushes >= fracture.MostTipPushes)
                {
                    tippingBodies.RemoveAt(i);
                    continue;
                }
                rb.WakeUp();
                if (push)
                {
                    tip.Seconds = 0f;
                    tip.Pushes++;
                    float missing = fracture.TipPushSpeed - Vector3.Dot(rb.linearVelocity, tip.Way);
                    if (missing > 0f)
                    {
                        TipPushes++;
                        rb.linearVelocity += missing * tip.Way;
                        rb.angularVelocity += missing / math.max(1f, tip.Height) * Vector3.Cross(Vector3.up, tip.Way);
                    }
                }
                tippingBodies[i] = tip;
            }
        }
    }
}
