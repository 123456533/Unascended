using System.Collections.Generic;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// The part that draws what still stands as one mesh per section (draw-call slice D4). A section is everything whose middle is
    /// in the same stretch of height, about 2 m each (<see cref="FractureData.MergeSectionHeight"/>). As with fallen bodies (slice D3,
    /// DestructibleStructure.Merging.cs) the merged mesh is only a copy to look at: every chunk keeps its object, collider and own mesh,
    /// and no rule looks at the copy.
    ///
    /// Before anything in a section breaks, falls or goes, its chunks draw themselves again, in the same frame. A hit too
    /// weak to break anything does that too. Once nothing has changed in it for a moment, it is merged again, in a frame without breaking work,
    /// one section or body per frame. A new tower and a loaded one start with single chunks and are merged the same way.
    ///
    /// The merged drawings are not under the structure's own object but beside it: its children are the chunks and nothing else.
    /// </summary>
    public sealed partial class DestructibleStructure
    {
        private sealed class Section
        {
            public int Number;
            public GameObject Merged;      // draws its chunks at once, or null while each draws itself
            public float MergeAt;          // earliest time for that
            public readonly List<int> Chunks = new List<int>();                  // drawn by it
            public readonly List<MeshRenderer> Hidden = new List<MeshRenderer>();   // theirs, switched off meanwhile
        }

        private readonly Dictionary<int, Section> sections = new Dictionary<int, Section>();
        private readonly List<Section> sectionsToMerge = new List<Section>();
        private Transform sectionRoot;
        private float sectionHeight;   // kept from Init, so a change of the value during Play cannot mix up the sections

        /// <summary>Sections of what stands that are drawn as one mesh now. For measuring and tests.</summary>
        public int SectionsMergedNow { get; private set; }

        /// <summary>How often a section was merged so far. For measuring and tests.</summary>
        public int SectionMergesSoFar { get; private set; }

        /// <summary>The merged drawing of a section, counted from 0 at the foot, or null while its chunks draw themselves. For measuring and tests.</summary>
        public GameObject MergedSection(int number) => sections.TryGetValue(number, out Section section) ? section.Merged : null;

        /// <summary>The merged drawing that shows a standing chunk, or null if it draws itself. For measuring and tests.</summary>
        public GameObject MergedDrawingOf(int chunkId)
        {
            foreach (KeyValuePair<int, Section> s in sections)
                if (s.Value.Merged != null && s.Value.Chunks.Contains(chunkId)) return s.Value.Merged;
            return null;
        }

        private int SectionAt(GameObject chunk) => Mathf.FloorToInt(chunk.transform.localPosition.y / sectionHeight);

        /// <summary>Has the section of a standing chunk merged again once it has been quiet for a while.</summary>
        private Section MergeSectionLater(GameObject chunk)
        {
            if (!(sectionHeight > 0f)) return null;
            int number = SectionAt(chunk);
            if (!sections.TryGetValue(number, out Section section)) sections.Add(number, section = new Section { Number = number });
            section.MergeAt = Time.time + fracture.MergeAfterSeconds;
            if (!sectionsToMerge.Contains(section)) sectionsToMerge.Add(section);
            return section;
        }

        /// <summary>
        /// Lets the chunks around a standing one draw themselves again, right away. Call before it breaks, falls or goes. Does
        /// nothing for chunks that have no object yet or are on something that fell.
        /// </summary>
        private void DrawSectionSingly(int chunkId)
        {
            if (!objects.TryGetValue(chunkId, out GameObject chunk) || chunk.transform.parent != transform) return;
            Section section = MergeSectionLater(chunk);
            if (section != null) SwitchBack(section);
        }

        private bool MergeNextSection(float time)
        {
            for (int i = 0; i < sectionsToMerge.Count; i++)
            {
                Section section = sectionsToMerge[i];
                if (time < section.MergeAt) continue;
                sectionsToMerge.RemoveAt(i--);
                if (MergeSection(section)) return true;
            }
            return false;
        }

        /// <summary>Returns false when there is nothing to put together.</summary>
        private bool MergeSection(Section section)
        {
            using var timing = BreakMarkers.MergeSection.Auto();
            SwitchBack(section);   // still merged when a piece of the section next to it landed in this one
            mergeMeshes.Clear();
            mergePlaces.Clear();
            for (int i = 0; i < Live.Count; i++)
            {
                GameObject chunk = objects[Live[i].Id];
                if (SectionAt(chunk) != section.Number) continue;
                section.Chunks.Add(Live[i].Id);
                section.Hidden.Add(chunk.GetComponent<MeshRenderer>());
                mergeMeshes.Add(chunk.GetComponent<MeshFilter>().sharedMesh);
                mergePlaces.Add(chunk.transform.localPosition);
            }
            if (mergeMeshes.Count < 2)
            {
                section.Chunks.Clear();
                section.Hidden.Clear();
                return false;
            }
            if (sectionRoot == null)
            {
                sectionRoot = new GameObject(name + " (merged drawing)").transform;
                sectionRoot.SetParent(transform.parent, false);
                sectionRoot.SetLocalPositionAndRotation(transform.localPosition, transform.localRotation);
            }
            section.Merged = MakeMergedDrawing("Merged section", sectionRoot);
            foreach (MeshRenderer chunk in section.Hidden) chunk.enabled = false;
            SectionsMergedNow++;
            SectionMergesSoFar++;
            return true;
        }

        private void SwitchBack(Section section)
        {
            if (section.Merged == null) return;
            using var timing = BreakMarkers.SwitchBack.Auto();
            foreach (MeshRenderer chunk in section.Hidden) chunk.enabled = true;
            section.Chunks.Clear();
            section.Hidden.Clear();
            DestroyMergedDrawing(section.Merged);
            section.Merged = null;
            SectionsMergedNow--;
        }

        private void ReleaseSections()
        {
            sections.Clear();
            sectionsToMerge.Clear();
            SectionsMergedNow = SectionMergesSoFar = 0;
            if (sectionRoot != null)
            {
                sectionRoot.gameObject.SetActive(false);   // Destroy waits until the end of the frame
                DestroySafely(sectionRoot.gameObject);
            }
            sectionRoot = null;
        }
    }
}
