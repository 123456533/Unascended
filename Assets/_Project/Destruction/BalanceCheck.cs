using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>One part that tips over, from <see cref="BalanceCheck.Find"/>.</summary>
    public struct TippingPart
    {
        /// <summary>Which way it tips, seen from above: from the edge of what holds it to its center of mass. Length 1.</summary>
        public double2 Way;

        /// <summary>How many metres its center of mass is above the height at which the check found it.</summary>
        public double Height;
    }

    /// <summary>
    /// Load-bearing failure, slice L3: does what stands keep its balance? At heights a fixed step apart, each connected part
    /// above that height is looked at. It keeps its balance when its center of mass (the point where all its weight can be thought
    /// to sit) lies over the outline around everything that still holds it from below or from the side, seen from above. If not, it
    /// tips over: it has to let go, and physics does the rest.
    ///
    /// The heights go from the top down, and the first one where something tips ends the search. So the break lies at the
    /// top of the damage: whatever stands well by itself under it stays.
    ///
    /// All the weight of a tipping part comes down on the stones at the edge it tips over. They are crushed: they crack like
    /// overloaded pillars (<see cref="PillarBreak"/>). Without that, a top stayed up on two sound stones in most real cuts.
    ///
    /// Simple on purpose: how strong the contacts are does not matter here (<see cref="LoadCheck"/> looks at that), and a part
    /// that hangs down or sticks out below the height belongs to what is above it as soon as the height is low enough.
    /// Pure data, no physics. It changes nothing in the lists, and the same chunks always give the same answer. The owner
    /// must call Dispose.
    /// </summary>
    public sealed class BalanceCheck : IDisposable
    {
        /// <summary>
        /// A center of mass less than this outside the outline (metres) still counts as over it. So an exact tie, such as half of a
        /// round base, stands, and does not depend on rounding.
        /// </summary>
        public const double EdgeTolerance = 0.01;

        // Two chunks that hold on to each other, or one on the floor (B is -1). The box around where they can touch, from above.
        private struct Contact
        {
            public int A, B;
            public double2 Low, High;
        }

        private NativeList<Contact> contacts, around;
        private NativeList<double4> weights;      // per chunk: middle of its volume x volume, volume
        private NativeList<double4> partWeights;  // the same for a whole part, at its first chunk
        private NativeList<double> middles;       // per chunk: height of the middle of its box
        private NativeList<int> group;            // per chunk above the height: the way to the first chunk of its part. -1: not above
        private NativeList<bool> changed;         // per part: something was added at this height
        private NativeList<double3> corners;
        private NativeList<double2> points, outline;
        private NativeList<double3x2> boxes;
        private double2 way;   // from the outline to the center of mass of the part looked at last
        private NativeList<OverloadedSpot> spots;
        private NativeList<TippingPart> parts;
        private NativeList<int> partOfTipping, numbers;   // numbers: the first chunk of each of the parts

        public BalanceCheck()
        {
            contacts = new NativeList<Contact>(1024, Allocator.Persistent);
            around = new NativeList<Contact>(256, Allocator.Persistent);
            weights = new NativeList<double4>(256, Allocator.Persistent);
            partWeights = new NativeList<double4>(256, Allocator.Persistent);
            middles = new NativeList<double>(256, Allocator.Persistent);
            group = new NativeList<int>(256, Allocator.Persistent);
            changed = new NativeList<bool>(256, Allocator.Persistent);
            corners = new NativeList<double3>(32, Allocator.Persistent);
            points = new NativeList<double2>(64, Allocator.Persistent);
            outline = new NativeList<double2>(64, Allocator.Persistent);
            boxes = new NativeList<double3x2>(256, Allocator.Persistent);
            spots = new NativeList<OverloadedSpot>(16, Allocator.Persistent);
            parts = new NativeList<TippingPart>(4, Allocator.Persistent);
            partOfTipping = new NativeList<int>(256, Allocator.Persistent);
            numbers = new NativeList<int>(4, Allocator.Persistent);
        }

        public void Dispose()
        {
            if (!contacts.IsCreated) return;
            contacts.Dispose();
            around.Dispose();
            weights.Dispose();
            partWeights.Dispose();
            middles.Dispose();
            group.Dispose();
            changed.Dispose();
            corners.Dispose();
            points.Dispose();
            outline.Dispose();
            boxes.Dispose();
            spots.Dispose();
            parts.Dispose();
            partOfTipping.Dispose();
            numbers.Dispose();
        }

        /// <summary>
        /// Looks for parts that lose their balance, at the highest height where there are any. Returns how many, 0 when everything
        /// is balanced. Call after what is not connected at all was taken out, with <paramref name="holds"/> up to date.
        /// Loose pieces hold nothing and are left out.
        /// </summary>
        /// <param name="step">Metres from one height to the next, above 0. The lowest is the floor.</param>
        /// <param name="leastVolume">Smaller parts are skipped, in cubic metres.</param>
        /// <param name="tipping">Gets the chunks of those parts, in the order of the list.</param>
        /// <param name="crushed">
        /// Gets the stones at the edge the parts tip over, or beyond it, in the order of the list. All the weight comes down on
        /// them, so they are crushed. Without this, physics would let a tower rest on a sliver, because its bodies never break.
        /// Where they are crushed is in <see cref="Spots"/>.
        /// </param>
        public int Find(LiveChunks live, Attachments holds, double step, double leastVolume, NativeList<int> tipping, NativeList<int> crushed)
        {
            if (!(step > 0.0)) throw new ArgumentOutOfRangeException(nameof(step), step, "Must be above 0.");
            tipping.Clear();
            crushed.Clear();
            spots.Clear();
            parts.Clear();
            partOfTipping.Clear();
            Fill(live, holds);
            int count = live.Count;
            double top = LiveChunks.FloorHeight;
            for (int i = 0; i < count; i++) if (!live[i].Loose) top = math.max(top, middles[i]);

            for (int level = (int)math.ceil((top - LiveChunks.FloorHeight) / step); level >= 0; level--)
            {
                if (!AddAbove(live, LiveChunks.FloorHeight + level * step)) continue;   // the same parts as one step higher
                numbers.Clear();
                for (int i = 0; i < count; i++)
                {
                    if (group[i] != i || !changed[i] || !(partWeights[i].w >= leastVolume)) continue;
                    changed[i] = false;   // from here on: true means it tips
                    if (IsBalanced(live, holds, i)) continue;
                    changed[i] = true;
                    FindCrushed(live, holds, i);
                    numbers.Add(i);
                    parts.Add(new TippingPart { Way = way, Height = partWeights[i].y / partWeights[i].w - (LiveChunks.FloorHeight + level * step) });
                }
                if (parts.Length == 0) continue;
                for (int i = 0; i < count; i++)
                {
                    int part = PartOf(i);
                    int number = part >= 0 ? numbers.AsArray().IndexOf(part) : -1;
                    if (number < 0) continue;
                    tipping.Add(live[i].Id);
                    partOfTipping.Add(number);
                }
                for (int i = 0; i < count; i++)
                    foreach (OverloadedSpot spot in spots)
                        if (spot.Chunk == live[i].Id)
                        {
                            crushed.Add(spot.Chunk);
                            break;
                        }
                return parts.Length;
            }
            return 0;
        }

        /// <summary>The parts the latest <see cref="Find"/> found. Read only.</summary>
        public NativeArray<TippingPart> Parts => parts.AsArray();

        /// <summary>For each chunk that Find put in its list: which of <see cref="Parts"/> it is in. Read only.</summary>
        public NativeArray<int> PartOfTipping => partOfTipping.AsArray();

        /// <summary>Where the latest <see cref="Find"/> found stones to crush, for <see cref="PillarBreak"/>. Read only.</summary>
        public NativeArray<OverloadedSpot> Spots => spots.AsArray();

        /// <summary>
        /// Finds the stones at the edge a part tips over, and any beyond it. Call right after <see cref="IsBalanced"/> said no:
        /// points and around still belong to this part.
        /// </summary>
        private void FindCrushed(LiveChunks live, Attachments holds, int part)
        {
            // The answer was clear before all contacts were looked at. For the exact edge they all count.
            foreach (Contact contact in around) AddCorners(live, holds, contact);
            if (points.Length == 0) return;
            DistanceTo(partWeights[part].xz / partWeights[part].w);
            double edge = double.MinValue;
            foreach (double2 point in points) edge = math.max(edge, math.dot(point, way));
            edge -= EdgeTolerance;
            for (int i = 0; i < group.Length; i++)
            {
                if (live[i].Loose) continue;
                var spot = new OverloadedSpot { Chunk = live[i].Id };
                if (PartOf(i) == part)
                {
                    // The part's own feet on the floor.
                    if (!live[i].Anchored || Furthest(boxes[i].c0.xz, boxes[i].c1.xz) < edge) continue;
                    spot.Area = live.FloorArea(i, out double3 middle);
                    spot.Point = (float3)middle;
                }
                else for (int above = 0; above < group.Length; above++)
                {
                    if (PartOf(above) != part || middles[above] <= middles[i] || !SeamTurner.Meet(boxes[i], boxes[above])) continue;
                    double3 low = math.max(boxes[i].c0, boxes[above].c0), high = math.min(boxes[i].c1, boxes[above].c1);
                    double area = (high.x - low.x) * (high.z - low.z);
                    if (area <= spot.Area || Furthest(low.xz, high.xz) < edge) continue;
                    spot.Area = area;
                    spot.Point = (float3)((low + high) * 0.5);
                }
                if (spot.Area > 0.0) spots.Add(spot);
            }
        }

        /// <summary>How far a box reaches along the way.</summary>
        private double Furthest(double2 low, double2 high) => math.dot(math.select(low, high, way > 0.0), way);

        private void Fill(LiveChunks live, Attachments holds)
        {
            int count = live.Count;
            contacts.Clear();
            weights.Clear();
            middles.Clear();
            boxes.Clear();
            group.Clear();
            changed.Clear();
            changed.Resize(count, NativeArrayOptions.ClearMemory);
            partWeights.Clear();
            partWeights.Resize(count, NativeArrayOptions.ClearMemory);
            for (int i = 0; i < count; i++)
            {
                boxes.Add(SeamTurner.Box(live.Shapes, i));
                middles.Add((boxes[i].c0.y + boxes[i].c1.y) * 0.5);
                weights.Add(Weigh(live.Shapes, i));
                group.Add(-1);
                if (live[i].Anchored && !live[i].Loose) contacts.Add(new Contact { A = i, B = -1, Low = boxes[i].c0.xz, High = boxes[i].c1.xz });
            }
            foreach (Attachment hold in holds.All)
            {
                int a = live.IndexOf(hold.A), b = live.IndexOf(hold.B);
                if (a < 0 || b < 0 || live[a].Loose || live[b].Loose) continue;
                contacts.Add(new Contact
                {
                    A = a, B = b, Low = math.max(boxes[a].c0.xz, boxes[b].c0.xz), High = math.min(boxes[a].c1.xz, boxes[b].c1.xz),
                });
            }
        }

        /// <summary>The middle of a chunk's volume times its volume, and the volume. Adds up four-cornered solids from the first corner.</summary>
        private static double4 Weigh(in ConvexPieces shapes, int index)
        {
            ConvexPiece info = shapes.Pieces[index];
            double3 origin = shapes.Corners[info.CornerStart], sum = double3.zero;
            double volume = 0.0;
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = shapes.Faces[info.FaceStart + f];
                double3 a = SeamTurner.Corner(shapes, info, face, 0) - origin;
                for (int k = 1; k + 1 < face.LoopCount; k++)
                {
                    double3 b = SeamTurner.Corner(shapes, info, face, k) - origin, c = SeamTurner.Corner(shapes, info, face, k + 1) - origin;
                    double one = math.dot(a, math.cross(b, c)) / 6.0;
                    volume += one;
                    sum += one * (a + b + c) / 4.0;   // the fourth corner is the origin
                }
            }
            return new double4(sum + origin * volume, volume);
        }

        /// <summary>
        /// Adds the chunks with their middle above this height to the parts, and joins parts that hold on to each other now.
        /// Returns false when there were none to add.
        /// </summary>
        private bool AddAbove(LiveChunks live, double height)
        {
            bool any = false;
            for (int i = 0; i < group.Length; i++)
            {
                changed[i] = false;
                if (group[i] >= 0 || live[i].Loose || !(middles[i] > height)) continue;
                group[i] = i;
                changed[i] = any = true;
            }
            if (!any) return false;
            foreach (Contact contact in contacts)
            {
                if (contact.B < 0) continue;
                int a = PartOf(contact.A), b = PartOf(contact.B);
                if (a < 0 || b < 0 || a == b) continue;
                int first = math.min(a, b);
                group[math.max(a, b)] = first;
                changed[first] = changed[a] || changed[b];
            }
            for (int i = 0; i < group.Length; i++) partWeights[i] = double4.zero;
            for (int i = 0; i < group.Length; i++)
            {
                int part = PartOf(i);
                if (part >= 0) partWeights[part] += weights[i];
            }
            return true;
        }

        /// <summary>The first chunk of the part a chunk is in, or -1 when it is not above the height. Shortens the way for later calls.</summary>
        private int PartOf(int index)
        {
            if (group[index] < 0) return -1;
            while (group[index] != index)
            {
                group[index] = group[group[index]];
                index = group[index];
            }
            return index;
        }

        /// <summary>
        /// Working out exactly where two chunks touch is slow, so it is done for as few contacts as possible: always the one that can
        /// reach furthest toward the center of mass, until that is inside or no other contact can reach it any more.
        /// </summary>
        private bool IsBalanced(LiveChunks live, Attachments holds, int part)
        {
            double2 center = partWeights[part].xz / partWeights[part].w;
            around.Clear();
            foreach (Contact contact in contacts)
                if (PartOf(contact.A) == part != (contact.B >= 0 && PartOf(contact.B) == part)) around.Add(contact);

            points.Clear();
            way = new double2(1.0, 0.0);   // any way will do to begin
            while (true)
            {
                int best = -1;
                double furthest = -EdgeTolerance;
                for (int i = 0; i < around.Length; i++)
                {
                    double reach = math.dot(math.select(around[i].Low, around[i].High, way > 0.0) - center, way);
                    if (reach < furthest || best >= 0 && reach == furthest) continue;
                    furthest = reach;
                    best = i;
                }
                if (best < 0) return false;   // everything lies on the other side
                AddCorners(live, holds, around[best]);
                around.RemoveAt(best);
                if (points.Length > 0 && DistanceTo(center) <= EdgeTolerance) return true;
            }
        }

        /// <summary>Adds the exact corners of where two chunks touch, or of where one stands on the floor, seen from above.</summary>
        private void AddCorners(LiveChunks live, Attachments holds, in Contact contact)
        {
            corners.Clear();
            if (contact.B < 0) live.FloorArea(contact.A, out _, corners);
            else holds.TouchingArea(live.Shapes, math.min(contact.A, contact.B), math.max(contact.A, contact.B), out _, corners);
            foreach (double3 corner in corners) points.Add(corner.xz);
        }

        /// <summary>How far a center of mass is outside the outline around the points, 0 inside. Sets way when it is outside.</summary>
        private double DistanceTo(double2 center)
        {
            SetOutline();
            double2 off = center - Nearest(center);
            double distance = math.length(off);
            if (distance > 0.0) way = off / distance;
            return distance;
        }

        private struct LeftFirst : System.Collections.Generic.IComparer<double2>
        {
            public int Compare(double2 a, double2 b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y);
        }

        private static double Turn(double2 a, double2 b, double2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        /// <summary>
        /// Fills outline: the tightest line around all points, like a rubber band, counterclockwise. A single point or two when that
        /// is all there is. Afterwards only its corners are left in points, because the others never matter again.
        /// </summary>
        private void SetOutline()
        {
            points.Sort(new LeftFirst());
            outline.Clear();
            // Along the bottom from left to right, then back along the top.
            for (int side = 0; side < 2; side++)
            {
                int start = outline.Length;
                for (int n = 0; n < points.Length; n++)
                {
                    double2 point = points[side == 0 ? n : points.Length - 1 - n];
                    while (outline.Length >= start + 2 && Turn(outline[outline.Length - 2], outline[outline.Length - 1], point) <= 0.0) outline.Length--;
                    outline.Add(point);
                }
                outline.Length--;   // the last one is the first of the other side
            }
            if (outline.Length == 0) outline.Add(points[0]);   // all points are the same
            points.Clear();
            points.AddRange(outline.AsArray());
        }

        /// <summary>The spot of the outline nearest to a point, or the point itself when it is inside.</summary>
        private double2 Nearest(double2 point)
        {
            bool inside = outline.Length > 2;
            double2 nearest = outline[0];
            for (int i = 0; i < outline.Length; i++)
            {
                double2 a = outline[i], b = outline[(i + 1) % outline.Length], along = b - a;
                if (Turn(a, b, point) < 0.0) inside = false;
                double length = math.lengthsq(along);
                double2 spot = length > 0.0 ? a + along * math.saturate(math.dot(point - a, along) / length) : a;
                if (math.distancesq(spot, point) < math.distancesq(nearest, point)) nearest = spot;
            }
            return inside ? point : nearest;
        }
    }
}
