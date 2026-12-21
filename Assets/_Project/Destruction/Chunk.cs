namespace Unascended.Destruction
{
    /// <summary>
    /// How far down the chunk hierarchy a chunk sits (docs/design/baseline-test.md, "The tower"):
    /// top-level slabs split into medium chunks, then shards, then rubble.
    /// </summary>
    public enum ChunkLevel : byte
    {
        Slab = 0,
        Medium = 1,
        Shard = 2,
        Rubble = 3,
    }

    /// <summary>
    /// One convex piece of a destructible object. A plain fixed-size struct so it can live in a
    /// NativeArray and be used from Burst jobs.
    ///
    /// The chunk's shape is the convex shape spanned by its corner points. Corners are not stored
    /// inside the chunk, because different chunks have different corner counts (a slab has 8,
    /// fracture pieces will vary). All corners live in one shared list, and the chunk records
    /// where its corners start in that list and how many there are.
    /// </summary>
    public struct Chunk
    {
        /// <summary>ParentId value for a chunk with no parent (a top-level slab).</summary>
        public const int NoParent = -1;

        /// <summary>Unique id within one object. Ids are assigned in build order, starting at 0.</summary>
        public int Id;

        /// <summary>Id of the chunk this one was broken from, or <see cref="NoParent"/>.</summary>
        public int ParentId;

        public ChunkLevel Level;

        /// <summary>
        /// True when the chunk is attached directly to an anchor (for the baseline tower: the
        /// bottom-layer slabs standing on the indestructible floor).
        /// </summary>
        public bool Anchored;

        /// <summary>Index of this chunk's first corner in the shared corner list.</summary>
        public int CornerStart;

        /// <summary>Number of corners this chunk has in the shared corner list.</summary>
        public int CornerCount;
    }
}
