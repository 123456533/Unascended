using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>
    /// Load-bearing failure, slice L1: can what stands carry its own weight? Each connection between two chunks, and between
    /// a chunk and the floor, carries at most its contact area times the material's
    /// <see cref="DestructibleMaterial.LoadStrength"/>. All weight must find a way down to the floor through them.
    ///
    /// The method is known as "maximum flow": weight runs through the connections like water through pipes of limited width, and
    /// takes every detour there is. If all of it arrives, the structure stands. If not, some connections are full, and the part
    /// above them has weight left over: that part cannot be held. Which part that is does not depend on the order in which
    /// the ways are tried (a known property of the method), and everything is counted in whole newtons, so the
    /// same chunks always give the same answer.
    ///
    /// Simple on purpose: being squeezed, pulled or pushed sideways all count the same, and nothing tips over.
    /// Pure data, no physics. It changes nothing in the lists. The owner must call Dispose.
    /// </summary>
    public sealed class LoadCheck : IDisposable
    {
        // Per chunk: weight that has not found a way yet, what the floor can still take from it, steps to the floor, and the
        // first pipe to look at. Newtons.
        private NativeList<long> left, floorLeft;
        private NativeList<int> steps, firstPipe, tryNext;
        private NativeList<double> volumes;

        // Pipes come in pairs, one each way, so the other one of pipe p is p ^ 1. "Next" is the next pipe of the same chunk.
        private NativeList<int> pipeTo, pipeNext;
        private NativeList<long> pipeLeft;

        private NativeList<int> queue, way;   // working space
        private NativeList<bool> marked, isPillar;

        public LoadCheck()
        {
            left = new NativeList<long>(256, Allocator.Persistent);
            floorLeft = new NativeList<long>(256, Allocator.Persistent);
            steps = new NativeList<int>(256, Allocator.Persistent);
            firstPipe = new NativeList<int>(256, Allocator.Persistent);
            tryNext = new NativeList<int>(256, Allocator.Persistent);
            volumes = new NativeList<double>(256, Allocator.Persistent);
            pipeTo = new NativeList<int>(2048, Allocator.Persistent);
            pipeNext = new NativeList<int>(2048, Allocator.Persistent);
            pipeLeft = new NativeList<long>(2048, Allocator.Persistent);
            queue = new NativeList<int>(256, Allocator.Persistent);
            way = new NativeList<int>(256, Allocator.Persistent);
            marked = new NativeList<bool>(256, Allocator.Persistent);
            isPillar = new NativeList<bool>(256, Allocator.Persistent);
        }

        public void Dispose()
        {
            if (!left.IsCreated) return;
            left.Dispose();
            floorLeft.Dispose();
            steps.Dispose();
            firstPipe.Dispose();
            tryNext.Dispose();
            volumes.Dispose();
            pipeTo.Dispose();
            pipeNext.Dispose();
            pipeLeft.Dispose();
            queue.Dispose();
            way.Dispose();
            marked.Dispose();
            isPillar.Dispose();
        }

        /// <summary>
        /// For a straight wall or tower that stands on its whole base: the share of the base that must be left to hold it up, when
        /// the gaps are spread around. Above 1 it cannot even carry itself. For tuning and the readout.
        /// </summary>
        public static double ShareNeeded(double height, double density, double gravity, double loadStrength) =>
            height * density * gravity / loadStrength;

        /// <summary>
        /// Looks for a part that is too heavy for the connections under it. Returns false when everything holds. Call after what
        /// is not connected at all was taken out, with <paramref name="holds"/> up to date. Loose pieces carry nothing.
        /// </summary>
        /// <param name="gravity">In metres per second squared.</param>
        /// <param name="tooHeavy">Gets the chunks that cannot be held, in the order of the list.</param>
        /// <param name="pillars">Gets the chunks that give way, in the order of the list: the smaller one at each overloaded connection,
        /// on either side of it.</param>
        public bool Find(LiveChunks live, Attachments holds, double density, double loadStrength, double gravity,
            NativeList<int> tooHeavy, NativeList<int> pillars)
        {
            tooHeavy.Clear();
            pillars.Clear();
            Fill(live, holds, density, loadStrength, gravity);
            while (MeasureSteps()) SendWeightDown();

            // Everything that weight without a way can still get to belongs to the part that is too heavy.
            int count = live.Count;
            marked.Clear();
            marked.Resize(count, NativeArrayOptions.ClearMemory);
            queue.Clear();
            for (int i = 0; i < count; i++)
            {
                if (left[i] <= 0) continue;
                marked[i] = true;
                queue.Add(i);
            }
            if (queue.Length == 0) return false;
            for (int q = 0; q < queue.Length; q++)
                for (int p = firstPipe[queue[q]]; p >= 0; p = pipeNext[p])
                {
                    if (pipeLeft[p] <= 0 || marked[pipeTo[p]]) continue;
                    marked[pipeTo[p]] = true;
                    queue.Add(pipeTo[p]);
                }

            isPillar.Clear();
            isPillar.Resize(count, NativeArrayOptions.ClearMemory);
            for (int p = 0; p < pipeTo.Length; p += 2)
            {
                int a = pipeTo[p + 1], b = pipeTo[p];
                if (marked[a] == marked[b]) continue;
                isPillar[volumes[b] < volumes[a] || volumes[b] == volumes[a] && b < a ? b : a] = true;
            }
            for (int i = 0; i < count; i++)
            {
                if (marked[i]) tooHeavy.Add(live[i].Id);
                if (isPillar[i] || marked[i] && live[i].Anchored) pillars.Add(live[i].Id);
            }
            return true;
        }

        private void Fill(LiveChunks live, Attachments holds, double density, double loadStrength, double gravity)
        {
            int count = live.Count;
            left.Clear();
            floorLeft.Clear();
            volumes.Clear();
            firstPipe.Clear();
            pipeTo.Clear();
            pipeNext.Clear();
            pipeLeft.Clear();
            for (int i = 0; i < count; i++)
            {
                double volume = live.VolumeOf(i);
                volumes.Add(volume);
                bool carries = !live[i].Loose;
                left.Add(carries ? Newtons(volume * density * gravity) : 0);
                floorLeft.Add(carries && live[i].Anchored ? Newtons(live.FloorArea(i) * loadStrength) : 0);
                firstPipe.Add(-1);
            }
            foreach (Attachment hold in holds.All)
            {
                int a = live.IndexOf(hold.A), b = live.IndexOf(hold.B);
                if (a < 0 || b < 0 || live[a].Loose || live[b].Loose) continue;
                long most = Newtons(hold.Area * loadStrength);
                AddPipe(a, b, most);
                AddPipe(b, a, most);
            }
        }

        private static long Newtons(double force) => (long)math.round(math.clamp(force, 0.0, 1e15));

        private void AddPipe(int from, int to, long most)
        {
            pipeTo.Add(to);
            pipeLeft.Add(most);
            pipeNext.Add(firstPipe[from]);
            firstPipe[from] = pipeTo.Length - 1;
        }

        /// <summary>
        /// Counts for each chunk the fewest connections with room left down to the floor, 1 for a chunk on the floor itself and -1
        /// for no way. Returns true if some weight still has a way.
        /// </summary>
        private bool MeasureSteps()
        {
            steps.Clear();
            queue.Clear();
            for (int i = 0; i < left.Length; i++)
            {
                steps.Add(floorLeft[i] > 0 ? 1 : -1);
                if (floorLeft[i] > 0) queue.Add(i);
            }
            bool any = false;
            for (int q = 0; q < queue.Length; q++)
            {
                int to = queue[q];
                any |= left[to] > 0;
                for (int p = firstPipe[to]; p >= 0; p = pipeNext[p])
                {
                    int from = pipeTo[p];
                    if (steps[from] >= 0 || pipeLeft[p ^ 1] <= 0) continue;
                    steps[from] = steps[to] + 1;
                    queue.Add(from);
                }
            }
            return any;
        }

        /// <summary>Sends as much weight as fits along the shortest ways, one way at a time.</summary>
        private void SendWeightDown()
        {
            tryNext.Clear();
            tryNext.AddRange(firstPipe.AsArray());
            for (int start = 0; start < left.Length; start++)
            {
                while (left[start] > 0 && steps[start] > 0)
                {
                    way.Clear();
                    int at = start;
                    while (true)
                    {
                        if (steps[at] == 1 && floorLeft[at] > 0)
                        {
                            Send(start, at);
                            break;
                        }
                        int p = steps[at] == 1 ? -1 : tryNext[at];
                        while (p >= 0 && (pipeLeft[p] <= 0 || steps[pipeTo[p]] != steps[at] - 1)) p = pipeNext[p];
                        if (steps[at] != 1) tryNext[at] = p;
                        if (p >= 0)
                        {
                            way.Add(p);
                            at = pipeTo[p];
                            continue;
                        }
                        // Dead end: nobody needs to try this chunk again this round. One step back.
                        steps[at] = -1;
                        if (way.Length == 0) break;
                        at = pipeTo[way[way.Length - 1] ^ 1];
                        way.Length--;
                    }
                }
            }
        }

        private void Send(int start, int end)
        {
            long amount = math.min(left[start], floorLeft[end]);
            for (int i = 0; i < way.Length; i++) amount = math.min(amount, pipeLeft[way[i]]);
            for (int i = 0; i < way.Length; i++)
            {
                pipeLeft[way[i]] -= amount;
                pipeLeft[way[i] ^ 1] += amount;
            }
            left[start] -= amount;
            floorLeft[end] -= amount;
        }
    }
}
