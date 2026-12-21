using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>
    /// The numbers from <see cref="TowerData"/>, copied into a plain struct so the builder needs
    /// no Unity objects and can later run inside a Burst job.
    /// </summary>
    public struct TowerShape
    {
        public float Height;
        public float OuterWidth;
        public int Sides;
        public float WallThickness;
        public int Layers;
        public int SlabsPerSideEvenLayers;
        public int SlabsPerSideOddLayers;

        public static TowerShape FromData(TowerData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            return new TowerShape
            {
                Height = data.Height,
                OuterWidth = data.OuterWidth,
                Sides = data.Sides,
                WallThickness = data.WallThickness,
                Layers = data.Layers,
                SlabsPerSideEvenLayers = data.SlabsPerSideEvenLayers,
                SlabsPerSideOddLayers = data.SlabsPerSideOddLayers,
            };
        }

        public float LayerHeight => Height / Layers;

        public int SlabsPerSide(int layer) => (layer % 2 == 0) ? SlabsPerSideEvenLayers : SlabsPerSideOddLayers;

        public int TotalSlabCount
        {
            get
            {
                int total = 0;
                for (int layer = 0; layer < Layers; layer++) total += Sides * SlabsPerSide(layer);
                return total;
            }
        }

        /// <summary>
        /// Volume of the tower's wall in cubic metres: (outer ring area - inner ring area) x height.
        /// A regular polygon whose flat sides are a distance r from its centre has area
        /// sides x r^2 x tan(pi / sides).
        /// </summary>
        public float WallVolume
        {
            get
            {
                float outer = OuterWidth * 0.5f;
                float inner = outer - WallThickness;
                return Sides * math.tan(math.PI / Sides) * (outer * outer - inner * inner) * Height;
            }
        }

        /// <summary>Same rules as the data validator. Throws if the shape cannot be built.</summary>
        public void Check()
        {
            if (!(Height > 0f)) throw new ArgumentException("Tower height must be above 0.");
            if (!(OuterWidth > 0f)) throw new ArgumentException("Tower width must be above 0.");
            if (Sides < 3) throw new ArgumentException("Tower needs at least 3 sides.");
            if (!(WallThickness > 0f)) throw new ArgumentException("Wall thickness must be above 0.");
            if (!(WallThickness < OuterWidth * 0.5f)) throw new ArgumentException("Wall must be thinner than half the width.");
            if (Layers < 1) throw new ArgumentException("Tower needs at least 1 layer.");
            if (SlabsPerSideEvenLayers < 1 || SlabsPerSideOddLayers < 1)
                throw new ArgumentException("Each side needs at least 1 slab.");
        }
    }

    /// <summary>
    /// Turns a tower shape into its top-level slabs (Step 1 of docs/design/baseline-test.md).
    ///
    /// Layout: the tower is centred on the origin with its base at y = 0. The ring lies flat in
    /// the X-Z plane, and side 0's flat face points along +X. Each side is a four-sided outline
    /// between the outer and inner ring edges, cut along its length into equal slabs. Cuts run
    /// straight toward the centre, so each slab is a flat-sided wedge block (convex) and
    /// neighbours share cut faces exactly, with no gaps and no overlaps.
    ///
    /// Output order: layer by layer from the bottom, then side by side, then slab by slab along
    /// the side. Ids follow that order. Slabs in layer 0 are anchored.
    /// </summary>
    public static class TowerBuilder
    {
        /// <summary>
        /// Clears both lists and fills them with the tower's slabs. Each chunk's 8 corners are
        /// written to <paramref name="corners"/> in the order described in <see cref="SlabGeometry"/>.
        /// </summary>
        public static void Build(in TowerShape shape, NativeList<Chunk> chunks, NativeList<float3> corners)
        {
            shape.Check();
            chunks.Clear();
            corners.Clear();

            int n = shape.Sides;
            float outerFlat = shape.OuterWidth * 0.5f;      // centre to outer flat face
            float innerFlat = outerFlat - shape.WallThickness;
            float toCorner = 1f / math.cos(math.PI / n);    // flat distance -> corner distance
            float outerR = outerFlat * toCorner;
            float innerR = innerFlat * toCorner;
            float layerHeight = shape.LayerHeight;

            for (int layer = 0; layer < shape.Layers; layer++)
            {
                float y0 = layer * layerHeight;
                // Computed directly, not y0 + layerHeight, so the top layer ends exactly at Height.
                float y1 = (layer + 1 == shape.Layers) ? shape.Height : (layer + 1) * layerHeight;
                int perSide = shape.SlabsPerSide(layer);

                for (int side = 0; side < n; side++)
                {
                    // Ring corners at both ends of this side. Offset by half a side so side 0
                    // faces +X.
                    float a0 = 2f * math.PI * (side - 0.5f) / n;
                    float a1 = 2f * math.PI * (side + 0.5f) / n;
                    float2 dir0 = new float2(math.cos(a0), math.sin(a0));
                    float2 dir1 = new float2(math.cos(a1), math.sin(a1));
                    float2 outer0 = dir0 * outerR, outer1 = dir1 * outerR;
                    float2 inner0 = dir0 * innerR, inner1 = dir1 * innerR;

                    for (int slab = 0; slab < perSide; slab++)
                    {
                        float t0 = (float)slab / perSide;
                        float t1 = (float)(slab + 1) / perSide;
                        float2 os = math.lerp(outer0, outer1, t0);
                        float2 oe = math.lerp(outer0, outer1, t1);
                        float2 ie = math.lerp(inner0, inner1, t1);
                        float2 iS = math.lerp(inner0, inner1, t0);

                        int start = corners.Length;
                        corners.Add(new float3(os.x, y0, os.y));
                        corners.Add(new float3(oe.x, y0, oe.y));
                        corners.Add(new float3(ie.x, y0, ie.y));
                        corners.Add(new float3(iS.x, y0, iS.y));
                        corners.Add(new float3(os.x, y1, os.y));
                        corners.Add(new float3(oe.x, y1, oe.y));
                        corners.Add(new float3(ie.x, y1, ie.y));
                        corners.Add(new float3(iS.x, y1, iS.y));

                        chunks.Add(new Chunk
                        {
                            Id = chunks.Length,
                            ParentId = Chunk.NoParent,
                            Level = ChunkLevel.Slab,
                            Anchored = layer == 0,
                            CornerStart = start,
                            CornerCount = SlabGeometry.CornerCount,
                        });
                    }
                }
            }
        }
    }
}
