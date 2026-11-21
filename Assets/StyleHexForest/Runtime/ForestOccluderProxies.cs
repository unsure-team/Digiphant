using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Rough volume of each scenery mesh as a set of spheres in mesh space, baked in the editor
/// (Tools/StyleHex Forest/Bake Occluder Proxies). ForestElephantCamera uses it to tell whether a tree's leaves
/// really stand between the camera and the elephant, without reading meshes at runtime.
/// </summary>
[CreateAssetMenu(menuName = "StyleHex Forest/Occluder Proxies")]
public sealed class ForestOccluderProxies : ScriptableObject
{
    public const string ResourcePath = "ForestOccluderProxies";

    [System.Serializable]
    public sealed class Entry
    {
        public Mesh mesh;
        [Tooltip("xyz = centre in mesh space, w = radius.")]
        public Vector4[] spheres;
    }

    [Min(0.1f)] public float cellSize = 1.2f;
    public List<Entry> entries = new List<Entry>();

    private Dictionary<Mesh, Vector4[]> lookup;

    public Vector4[] SpheresFor(Mesh mesh)
    {
        if (!mesh) return null;
        if (lookup == null)
        {
            lookup = new Dictionary<Mesh, Vector4[]>();
            foreach (Entry entry in entries)
                if (entry != null && entry.mesh && entry.spheres != null) lookup[entry.mesh] = entry.spheres;
        }
        return lookup.TryGetValue(mesh, out Vector4[] spheres) ? spheres : null;
    }

    private void OnValidate() => lookup = null;

    /// <summary>
    /// Splits the mesh surface into cells of cellSize and puts one sphere at the middle of the points in each cell.
    /// Points are the triangle corners, edge midpoints and centres, so big leaf cards still fill their cells.
    /// </summary>
    public static Vector4[] Bake(Vector3[] vertices, int[] triangles, float cellSize)
    {
        var sums = new Dictionary<Vector3Int, Vector4>();
        void Add(Vector3 p)
        {
            var key = new Vector3Int(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.y / cellSize), Mathf.FloorToInt(p.z / cellSize));
            sums.TryGetValue(key, out Vector4 sum);
            sums[key] = sum + new Vector4(p.x, p.y, p.z, 1f);
        }
        for (int i = 0; i + 2 < triangles.Length; i += 3)
        {
            Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
            Add(a); Add(b); Add(c);
            Add((a + b) * 0.5f); Add((b + c) * 0.5f); Add((c + a) * 0.5f);
            Add((a + b + c) / 3f);
        }
        var spheres = new Vector4[sums.Count];
        int n = 0;
        float radius = cellSize * 0.6f;
        foreach (Vector4 sum in sums.Values) spheres[n++] = new Vector4(sum.x / sum.w, sum.y / sum.w, sum.z / sum.w, radius);
        return spheres;
    }
}
