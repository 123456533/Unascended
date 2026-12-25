using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>A place where a structure cannot carry its weight, and the chunk that cracks there (slice L2).</summary>
    public struct OverloadedSpot
    {
        /// <summary>The smaller of the two chunks that touch there, or the one that stands on the floor there.</summary>
        public int Chunk;

        /// <summary>The middle of where they touch.</summary>
        public float3 Point;

        /// <summary>How much they touch, in square metres. All of it is overloaded, so more area means more weight.</summary>
        public double Area;

        /// <summary>
        /// True for a second spot at the same place: the other chunk gives way too, but most often the cracks of the first
        /// have broken it already.
        /// </summary>
        public bool Other;
    }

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
    /// Simple on purpose: being squeezed, pulled or pushed sideways all count the same. Tipping over is <see cref="BalanceCheck"/>.
    /// Pure data, no physics. It changes nothing in the lists. The owner must call Dispose.
    /// </summary>
    public sealed class LoadCheck : IDisposable
    {
        // Per chunk: weight that has not found a way yet, what the floor can still take from it, steps to the floor, and the
        // first pipe to look at. Newtons.
        private NativeList<long> left, floorLeft;
        private NativeList<int> steps, firstPipe, tryNext;
        private NativeList<double> volumes, partWeight;

        // Pipes come in pairs, one each way, so the other one of pipe p is p ^ 1. "Next" is the next pipe of the same chunk.
        private NativeList<int> pipeTo, pipeNext;
        private NativeList<long> pipeLeft;

        private NativeList<int> queue, way;   // working space
        private NativeList<bool> marked, isPillar;
        private NativeList<OverloadedSpot> spots;

        public LoadCheck()
        {
            spots = new NativeList<OverloadedSpot>(32, Allocator.Persistent);
            left = new NativeList<long>(256, Allocator.Persistent);
            floorLeft = new NativeList<long>(256, Allocator.Persistent);
            steps = new NativeList<int>(256, Allocator.Persistent);
            firstPipe = new NativeList<int>(256, Allocator.Persistent);
            tryNext = new NativeList<int>(256, Allocator.Persistent);
            volumes = new NativeList<double>(256, Allocator.Persistent);
            partWeight = new NativeList<double>(256, Allocator.Persistent);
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
            spots.Dispose();
            left.Dispose();
            floorLeft.Dispose();
            steps.Dispose();
            firstPipe.Dispose();
            tryNext.Dispose();
            volumes.Dispose();
            partWeight.Dispose();
            pipeTo.Dispose();
            pipeNext.Dispose();
            pipeLeft.Dispose();
            queue.Dispose();
            way.Dispose();
            marked.Dispose();
            isPillar.Dispose();
        }

        /// <summary>
        /// Where the latest <see cref="Find"/> found overloaded connections: the most weight first, all second spots after all
        /// first ones, otherwise in the order of the list. Read only.
        /// </summary>
        public NativeArray<OverloadedSpot> Spots => spots.AsArray();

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
        /// <param name="pillars">
        /// Gets the chunks that give way, in the order of the list. At each overloaded connection: the chunk that held the part
        /// up, when it is too thin to carry that whole part by itself (or the top would come to rest on its stump); and the chunk above
        /// when it is the smaller of the two, or when the other one is sound. Standing on the floor, only the chunk itself.
        /// </param>
        public bool Find(LiveChunks live, Attachments holds, double density, double loadStrength, double gravity,
            NativeList<int> tooHeavy, NativeList<int> pillars)
        {
            tooHeavy.Clear();
            pillars.Clear();
            spots.Clear();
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

            WeighParts(density, gravity);
            isPillar.Clear();
            isPillar.Resize(count, NativeArrayOptions.ClearMemory);
            for (int p = 0; p < pipeTo.Length; p += 2)
            {
                int above = pipeTo[p + 1], under = pipeTo[p];
                if (marked[above] == marked[under]) continue;
                if (marked[under]) (above, under) = (under, above);
                bool thin = Thickness(live, under) * loadStrength < partWeight[above];
                if (thin) isPillar[under] = true;
                if (!thin || volumes[above] < volumes[under]) isPillar[above] = true;

                int smaller = volumes[above] < volumes[under] || volumes[above] == volumes[under] && !thin ? above : under;
                int other = smaller == above ? under : above;
                double area = holds.TouchingArea(live.Shapes, math.min(above, under), math.max(above, under), out double3 middle);
                var spot = new OverloadedSpot { Chunk = live[smaller].Id, Point = (float3)middle, Area = area };
                spots.Add(spot);
                if (!isPillar[other]) continue;
                spot.Chunk = live[other].Id;
                spot.Other = true;
                spots.Add(spot);
            }
            for (int i = 0; i < count; i++)
            {
                if (marked[i]) tooHeavy.Add(live[i].Id);
                if (isPillar[i] || marked[i] && live[i].Anchored) pillars.Add(live[i].Id);
                if (!marked[i] || !live[i].Anchored) continue;
                double area = live.FloorArea(i, out double3 middle);
                spots.Add(new OverloadedSpot { Chunk = live[i].Id, Point = (float3)middle, Area = area });
            }
            spots.Sort(new MostWeightFirst());
            return true;
        }

        private struct MostWeightFirst : System.Collections.Generic.IComparer<OverloadedSpot>
        {
            public int Compare(OverloadedSpot a, OverloadedSpot b)
            {
                if (a.Other != b.Other) return a.Other ? 1 : -1;
                if (a.Area != b.Area) return b.Area.CompareTo(a.Area);
                if (a.Chunk != b.Chunk) return a.Chunk.CompareTo(b.Chunk);
                // The same chunk and area at two places: any fixed order will do.
                return a.Point.x != b.Point.x ? a.Point.x.CompareTo(b.Point.x)
                    : a.Point.y != b.Point.y ? a.Point.y.CompareTo(b.Point.y) : a.Point.z.CompareTo(b.Point.z);
            }
        }

        /// <summary>Fills partWeight: for each chunk that is too heavy, the weight of everything it still hangs together with.</summary>
        private void WeighParts(double density, double gravity)
        {
            partWeight.Clear();
            partWeight.Resize(marked.Length, NativeArrayOptions.ClearMemory);
            for (int first = 0; first < marked.Length; first++)
            {
                if (!marked[first] || partWeight[first] > 0.0) continue;
                queue.Clear();
                queue.Add(first);
                partWeight[first] = 1.0;   // seen
                double sum = 0.0;
                for (int q = 0; q < queue.Length; q++)
                {
                    sum += volumes[queue[q]];
                    for (int p = firstPipe[queue[q]]; p >= 0; p = pipeNext[p])
                    {
                        if (!marked[pipeTo[p]] || partWeight[pipeTo[p]] > 0.0) continue;
                        partWeight[pipeTo[p]] = 1.0;
                        queue.Add(pipeTo[p]);
                    }
                }
                for (int q = 0; q < queue.Length; q++) partWeight[queue[q]] = math.max(1.0, sum * density * gravity);
            }
        }

        /// <summary>How much stone there is across a chunk to carry weight, in square metres: its average level cross-section.</summary>
        private double Thickness(LiveChunks live, int index)
        {
            ConvexPiece info = live.Shapes.Pieces[index];
            double low = double.MaxValue, high = double.MinValue;
            for (int c = 0; c < info.CornerCount; c++)
            {
                double y = live.Shapes.Corners[info.CornerStart + c].y;
                low = math.min(low, y);
                high = math.max(high, y);
            }
            return volumes[index] / (high - low);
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
