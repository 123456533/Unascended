using System.Collections.Generic;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// The part that draws a fallen body of several chunks as one mesh (draw-call slice D3), so it costs one draw call instead of
    /// one per chunk. The merged mesh is only a copy to look at (<see cref="DrawnMeshMerger"/>), on an object of its own under
    /// the body. Every chunk keeps its object, its collider and its own mesh, which is just not drawn meanwhile. Nothing else looks at
    /// the copy: breaking, attachments, checks, saves and the cap on bodies work on the chunks.
    ///
    /// It is made a moment after the body was let go, in a frame without breaking work, one body per frame. Anything that can
    /// change the body (a hit, even one too weak to break it, a landing that breaks it, its removal) switches it back to
    /// single chunks first, in the same frame. A bump that breaks nothing leaves it merged: it looks the same either way.
    /// </summary>
    public sealed partial class DestructibleStructure
    {
        private readonly List<FallenBody> toMerge = new List<FallenBody>();
        private readonly List<Mesh> mergeMeshes = new List<Mesh>();         // working space
        private readonly List<Vector3> mergePlaces = new List<Vector3>();   // working space

        /// <summary>Bodies drawn as one mesh now. For measuring and tests.</summary>
        public int MergedNow { get; private set; }

        /// <summary>How often a body was merged so far. For measuring and tests.</summary>
        public int MergesSoFar { get; private set; }

        /// <summary>
        /// Merges the drawing of the next body or section of the structure whose turn it is, if there is room in this frame: no
        /// breaking work was done in it, and none waits. Returns true if it did. Call once per frame, after the breaking.
        /// </summary>
        /// <param name="time">Seconds, on the same clock as <see cref="Time.time"/>.</param>
        public bool MergeNext(int frame, float time)
        {
            if (toMerge.Count == 0 && sectionsToMerge.Count == 0 || IsBuilding || anyLanding || frame == workFrame) return false;
            for (int i = 0; i < toMerge.Count; i++)
            {
                FallenBody body = toMerge[i];
                bool gone = body.Gone || body.Rb == null || body.Chunks.Count < 2;
                if (!gone && time < body.MergeAt) continue;
                toMerge.RemoveAt(i--);
                if (gone) continue;
                Merge(body);
                return true;
            }
            return MergeNextSection(time);
        }

        /// <summary>Practises merging and switching back on everything that fell and stands. See <see cref="TowerSpawner.WarmUp"/>.</summary>
        public void WarmUpMerging()
        {
            while (MergeNext(workFrame + 1, float.PositiveInfinity)) { }
            foreach (KeyValuePair<int, FallenBody> b in fallenBodies) DrawSingly(b.Value);
            foreach (KeyValuePair<int, Section> s in sections) SwitchBack(s.Value);
        }

        private void MergeLater(FallenBody body)
        {
            if (body.Chunks.Count < 2) return;
            body.MergeAt = Time.time + fracture.MergeAfterSeconds;
            if (!toMerge.Contains(body)) toMerge.Add(body);
        }

        private void Merge(FallenBody body)
        {
            using var timing = BreakMarkers.Merge.Auto();
            mergeMeshes.Clear();
            mergePlaces.Clear();
            foreach (int id in body.Chunks)
            {
                GameObject chunk = objects[id];
                mergeMeshes.Add(chunk.GetComponent<MeshFilter>().sharedMesh);
                mergePlaces.Add(chunk.transform.localPosition);
                chunk.GetComponent<MeshRenderer>().enabled = false;
            }
            body.Merged = MakeMergedDrawing("Merged drawing", body.Rb.transform);
            MergedNow++;
            MergesSoFar++;
        }

        /// <summary>An object that draws everything in <see cref="mergeMeshes"/> at once.</summary>
        private GameObject MakeMergedDrawing(string drawingName, Transform parent)
        {
            Mesh mesh = DrawnMeshMerger.Merge(drawingName, mergeMeshes, mergePlaces);
            pieceMeshes.Add(mesh);
            var drawing = new GameObject(drawingName);
            drawing.transform.SetParent(parent, false);
            drawing.AddComponent<MeshFilter>().sharedMesh = mesh;
            drawing.AddComponent<MeshRenderer>().sharedMaterial = stone;
            return drawing;
        }

        private void DestroyMergedDrawing(GameObject drawing)
        {
            Mesh mesh = drawing.GetComponent<MeshFilter>().sharedMesh;
            drawing.SetActive(false);   // Destroy waits until the end of the frame
            DestroySafely(drawing);
            pieceMeshes.Remove(mesh);
            DestroySafely(mesh);
        }

        /// <summary>Draws the chunks of a body one by one again, right away. It is merged again after a while without being touched.</summary>
        private void DrawSingly(FallenBody body)
        {
            if (body.Merged != null)
            {
                foreach (int id in body.Chunks) objects[id].GetComponent<MeshRenderer>().enabled = true;
                RemoveMerged(body);
            }
            MergeLater(body);
        }

        private void RemoveMerged(FallenBody body)
        {
            if (body.Merged == null) return;
            DestroyMergedDrawing(body.Merged);
            body.Merged = null;
            MergedNow--;
        }
    }
}
