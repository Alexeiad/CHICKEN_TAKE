using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Splines;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
public class RoadPieceBuilder : MonoBehaviour
{
    [System.Serializable]
    public struct RoadSection
    {
        public string name;
        [Min(0)] public int startPiece;
        [Tooltip("-1 = до конца дороги")]
        public int endPiece;
        public Mesh mesh;
        public Material material;
    }

    [System.Serializable]
    public struct PieceOverride
    {
        public int index;
        public Mesh mesh;
        public Material material;
    }

    public SplineContainer container;

    [Header("Участки дороги (меш + материал на диапазон кусков)")]
    public List<RoadSection> sections = new List<RoadSection>();

    [Header("Кусок дороги по умолчанию")]
    [Tooltip("Меш куска по умолчанию. Его длина по Z задаёт шаг кусков")]
    public Mesh pieceMesh;
    [Tooltip("Материал по умолчанию")]
    public Material pieceMaterial;

    [Tooltip("Точечные замены для конкретного номера куска (поверх sections)")]
    public List<PieceOverride> overrides = new List<PieceOverride>();

    [Tooltip("На сколько полосок каждый кусок режется вдоль дороги, чтобы гнуться по сплайну. Больше = плавнее в поворотах")]
    [Range(2, 64)] public int bendSegments = 16;

    public bool addColliders = true;
    public bool autoRebuild = true;

    const string PiecePrefix = "Piece_";
    const string GeneratedMeshName = "RoadPieceMesh";
    const float Tolerance = 0.001f;

    class SrcData
    {
        public Vector3[] v;
        public Vector3[] n;
        public Vector4[] t;
        public Vector2[] uv, uv2;
        public Color[] c;
        public int[][] tris;
        public Bounds bounds;
        public int segments;
    }

    readonly Dictionary<Mesh, SrcData> _srcCache = new Dictionary<Mesh, SrcData>();

    readonly List<Vector3[]> _cachePts = new List<Vector3[]>();
    readonly List<Mesh> _cacheMesh = new List<Mesh>();
    readonly List<Material> _cacheMat = new List<Material>();
    int _cacheSegments;
    bool _dirty;

    void OnEnable()
    {
        if (container == null)
            container = GetComponent<SplineContainer>();
        Spline.Changed += OnSplineChanged;
        if (autoRebuild)
            RequestRebuild();
    }

    void OnDisable()
    {
        Spline.Changed -= OnSplineChanged;
#if UNITY_EDITOR
        EditorApplication.delayCall -= DelayedRebuild;
#endif
    }

    void OnValidate()
    {
        if (autoRebuild)
            RequestRebuild();
    }

    void LateUpdate()
    {
        if (_dirty)
        {
            _dirty = false;
            Build(false);
        }
    }

    void OnSplineChanged(Spline s, int knotIndex, SplineModification mod)
    {
        if (autoRebuild && container != null && s == container.Spline)
            RequestRebuild();
    }

    void RequestRebuild()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            EditorApplication.delayCall -= DelayedRebuild;
            EditorApplication.delayCall += DelayedRebuild;
            return;
        }
#endif
        _dirty = true;
    }

#if UNITY_EDITOR
    void DelayedRebuild()
    {
        if (this == null || !enabled)
            return;
        Build(false);
    }
#endif

    [ContextMenu("Rebuild Changed Pieces")]
    public void RebuildChanged() => Build(false);

    [ContextMenu("Rebuild All Pieces")]
    public void RebuildAll()
    {
        _srcCache.Clear();
        Build(true);
    }

    public void SetPiece(int index, Mesh mesh, Material material)
    {
        overrides.RemoveAll(o => o.index == index);
        if (mesh != null || material != null)
            overrides.Add(new PieceOverride { index = index, mesh = mesh, material = material });
        Build(false);
    }

    Mesh GetStepMesh()
    {
        if (pieceMesh != null)
            return pieceMesh;
        for (int i = 0; i < sections.Count; i++)
            if (sections[i].mesh != null)
                return sections[i].mesh;
        return null;
    }

    void Build(bool force)
    {
        if (container == null)
            container = GetComponent<SplineContainer>();
        if (container == null || container.Splines.Count == 0)
            return;
        Spline spline = container.Spline;
        if (spline == null || spline.Count < 2)
            return;

        Mesh stepMesh = GetStepMesh();
        if (stepMesh == null)
            return;

        float pieceLen = stepMesh.bounds.size.z;
        if (pieceLen < 0.1f)
            return;

        float total = container.CalculateLength(0);
        if (total < pieceLen * 0.5f)
            return;

        if (_cacheSegments != bendSegments)
        {
            _cacheSegments = bendSegments;
            force = true;
        }

        int count = Mathf.Max(1, Mathf.RoundToInt(total / pieceLen));

        List<GameObject> pieces = CollectPieces(count);
        while (_cachePts.Count < count)
        {
            _cachePts.Add(null);
            _cacheMesh.Add(null);
            _cacheMat.Add(null);
        }
        if (_cachePts.Count > count)
        {
            _cachePts.RemoveRange(count, _cachePts.Count - count);
            _cacheMesh.RemoveRange(count, _cacheMesh.Count - count);
            _cacheMat.RemoveRange(count, _cacheMat.Count - count);
        }

        int K = bendSegments;
        for (int i = 0; i < count; i++)
        {
            PieceFor(i, stepMesh, out Mesh mesh, out Material mat);
            if (mesh == null)
                continue;

            float s0 = i * pieceLen;
            float s1 = i == count - 1 ? total : s0 + pieceLen;

            var P = new Vector3[K + 1];
            var F = new Vector3[K + 1];
            var R = new Vector3[K + 1];
            var U = new Vector3[K + 1];
            for (int k = 0; k <= K; k++)
            {
                float s = Mathf.Lerp(s0, s1, (float)k / K);
                container.Evaluate(0, Mathf.Clamp01(s / total), out var pos, out var tan, out var upv);

                Vector3 f = (Vector3)tan;
                if (f.sqrMagnitude < 1e-8f)
                    f = k > 0 ? F[k - 1] : Vector3.forward;
                f.Normalize();

                Vector3 r = Vector3.Cross(Vector3.up, f);
                if (r.sqrMagnitude < 1e-6f)
                    r = Vector3.right;
                r.Normalize();

                P[k] = (Vector3)pos;
                F[k] = f;
                R[k] = r;
                U[k] = Vector3.Cross(f, r).normalized;
            }

            bool hasMesh = pieces[i].GetComponent<MeshFilter>().sharedMesh != null;
            if (!force && hasMesh && mesh == _cacheMesh[i] && mat == _cacheMat[i] && Same(P, _cachePts[i]))
                continue;

            BuildPiece(pieces[i], GetSrc(mesh, K), mat, P, F, R, U);
            _cachePts[i] = P;
            _cacheMesh[i] = mesh;
            _cacheMat[i] = mat;
        }
    }

    void PieceFor(int index, Mesh defaultMesh, out Mesh mesh, out Material mat)
    {
        mesh = defaultMesh;
        mat = pieceMaterial;

        for (int i = 0; i < sections.Count; i++)
        {
            RoadSection sec = sections[i];
            int start = Mathf.Max(0, sec.startPiece);
            int end = sec.endPiece < 0 ? int.MaxValue : sec.endPiece;
            if (index >= start && index <= end)
            {
                if (sec.mesh != null) mesh = sec.mesh;
                if (sec.material != null) mat = sec.material;
            }
        }

        for (int i = 0; i < overrides.Count; i++)
        {
            if (overrides[i].index != index)
                continue;
            if (overrides[i].mesh != null) mesh = overrides[i].mesh;
            if (overrides[i].material != null) mat = overrides[i].material;
            return;
        }
    }

    SrcData GetSrc(Mesh m, int segments)
    {
        if (_srcCache.TryGetValue(m, out SrcData d) && d.segments == segments)
            return d;
        d = Subdivide(m, segments);
        _srcCache[m] = d;
        return d;
    }

    List<GameObject> CollectPieces(int count)
    {
        var list = new List<GameObject>(count);
        for (int i = 0; i < count; i++)
        {
            Transform t = transform.Find(PiecePrefix + i);
            GameObject go;
            if (t == null)
            {
                go = new GameObject(PiecePrefix + i, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(transform, false);
            }
            else
                go = t.gameObject;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            list.Add(go);
        }

        for (int i = count; ; i++)
        {
            Transform t = transform.Find(PiecePrefix + i);
            if (t == null)
                break;
            var mf = t.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name == GeneratedMeshName)
                Kill(mf.sharedMesh);
            Kill(t.gameObject);
        }
        return list;
    }

    void BuildPiece(GameObject go, SrcData src, Material mat, Vector3[] P, Vector3[] F, Vector3[] R, Vector3[] U)
    {
        var mf = go.GetComponent<MeshFilter>();
        var mr = go.GetComponent<MeshRenderer>();

        Mesh dst = mf.sharedMesh;
        if (dst == null || dst.name != GeneratedMeshName)
            dst = new Mesh { name = GeneratedMeshName };
        dst.Clear();
        Deform(src, dst, P, F, R, U);
        mf.sharedMesh = dst;

        var mats = new Material[Mathf.Max(1, src.tris.Length)];
        for (int i = 0; i < mats.Length; i++)
            mats[i] = mat;
        mr.sharedMaterials = mats;

        if (addColliders)
        {
            var mc = go.GetComponent<MeshCollider>();
            if (mc == null)
                mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = null;
            mc.sharedMesh = dst;
        }
    }

    static SrcData Subdivide(Mesh m, int segments)
    {
        Bounds b = m.bounds;
        float maxDz = Mathf.Max(0.01f, b.size.z / segments) * 1.001f;

        var V = new List<Vector3>(m.vertices);
        int n0 = V.Count;
        Vector3[] sn = m.normals;
        Vector4[] st = m.tangents;
        Vector2[] suv = m.uv;
        Vector2[] suv2 = m.uv2;
        Color[] sc = m.colors;
        var N = sn.Length == n0 ? new List<Vector3>(sn) : null;
        var T = st.Length == n0 ? new List<Vector4>(st) : null;
        var UV = suv.Length == n0 ? new List<Vector2>(suv) : null;
        var UV2 = suv2.Length == n0 ? new List<Vector2>(suv2) : null;
        var C = sc.Length == n0 ? new List<Color>(sc) : null;

        var mids = new Dictionary<long, int>();
        int Mid(int a, int c)
        {
            long key = a < c ? ((long)a << 32) | (uint)c : ((long)c << 32) | (uint)a;
            if (mids.TryGetValue(key, out int idx))
                return idx;
            idx = V.Count;
            V.Add((V[a] + V[c]) * 0.5f);
            if (N != null) N.Add((N[a] + N[c]).normalized);
            if (T != null)
            {
                Vector3 tv = ((Vector3)T[a] + (Vector3)T[c]).normalized;
                T.Add(new Vector4(tv.x, tv.y, tv.z, T[a].w));
            }
            if (UV != null) UV.Add((UV[a] + UV[c]) * 0.5f);
            if (UV2 != null) UV2.Add((UV2[a] + UV2[c]) * 0.5f);
            if (C != null) C.Add(Color.Lerp(C[a], C[c], 0.5f));
            mids[key] = idx;
            return idx;
        }

        var tris = new int[m.subMeshCount][];
        var stack = new Stack<Vector3Int>();
        for (int sm = 0; sm < m.subMeshCount; sm++)
        {
            int[] src = m.GetTriangles(sm);
            var outT = new List<int>(src.Length * segments);
            for (int i = 0; i + 2 < src.Length; i += 3)
                stack.Push(new Vector3Int(src[i], src[i + 1], src[i + 2]));

            while (stack.Count > 0)
            {
                Vector3Int tr = stack.Pop();
                int a = tr.x, bb = tr.y, c = tr.z;
                float zab = Mathf.Abs(V[a].z - V[bb].z);
                float zbc = Mathf.Abs(V[bb].z - V[c].z);
                float zca = Mathf.Abs(V[c].z - V[a].z);
                float mx = Mathf.Max(zab, Mathf.Max(zbc, zca));
                if (mx <= maxDz || V.Count > 2000000)
                {
                    outT.Add(a); outT.Add(bb); outT.Add(c);
                    continue;
                }
                if (mx == zab)
                {
                    int mm = Mid(a, bb);
                    stack.Push(new Vector3Int(a, mm, c));
                    stack.Push(new Vector3Int(mm, bb, c));
                }
                else if (mx == zbc)
                {
                    int mm = Mid(bb, c);
                    stack.Push(new Vector3Int(a, bb, mm));
                    stack.Push(new Vector3Int(a, mm, c));
                }
                else
                {
                    int mm = Mid(c, a);
                    stack.Push(new Vector3Int(a, bb, mm));
                    stack.Push(new Vector3Int(mm, bb, c));
                }
            }
            tris[sm] = outT.ToArray();
        }

        return new SrcData
        {
            v = V.ToArray(),
            n = N?.ToArray(),
            t = T?.ToArray(),
            uv = UV?.ToArray(),
            uv2 = UV2?.ToArray(),
            c = C?.ToArray(),
            tris = tris,
            bounds = b,
            segments = segments
        };
    }

    static void Deform(SrcData src, Mesh dst, Vector3[] P, Vector3[] F, Vector3[] R, Vector3[] U)
    {
        float minZ = src.bounds.min.z;
        float len = Mathf.Max(1e-4f, src.bounds.size.z);
        int K = P.Length - 1;

        Vector3[] sv = src.v;
        bool hasN = src.n != null;
        bool hasT = src.t != null;

        var dv = new Vector3[sv.Length];
        var dn = hasN ? new Vector3[sv.Length] : null;
        var dt = hasT ? new Vector4[sv.Length] : null;

        for (int j = 0; j < sv.Length; j++)
        {
            Vector3 v = sv[j];
            float t = Mathf.Clamp01((v.z - minZ) / len) * K;
            int k = Mathf.Min((int)t, K - 1);
            float a = t - k;

            Vector3 p = Vector3.Lerp(P[k], P[k + 1], a);
            Vector3 f = Vector3.Lerp(F[k], F[k + 1], a).normalized;
            Vector3 r = Vector3.Lerp(R[k], R[k + 1], a).normalized;
            Vector3 u = Vector3.Lerp(U[k], U[k + 1], a).normalized;

            dv[j] = p + r * v.x + u * v.y;

            if (hasN)
            {
                Vector3 nn = src.n[j];
                dn[j] = (r * nn.x + u * nn.y + f * nn.z).normalized;
            }
            if (hasT)
            {
                Vector4 tg = src.t[j];
                Vector3 w = (r * tg.x + u * tg.y + f * tg.z).normalized;
                dt[j] = new Vector4(w.x, w.y, w.z, tg.w);
            }
        }

        dst.indexFormat = sv.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        dst.vertices = dv;
        if (hasN) dst.normals = dn;
        if (hasT) dst.tangents = dt;
        if (src.uv != null) dst.uv = src.uv;
        if (src.uv2 != null) dst.uv2 = src.uv2;
        if (src.c != null) dst.colors = src.c;
        dst.subMeshCount = src.tris.Length;
        for (int m = 0; m < src.tris.Length; m++)
            dst.SetTriangles(src.tris[m], m);
        if (!hasN)
            dst.RecalculateNormals();
        dst.RecalculateBounds();
    }

    static bool Same(Vector3[] a, Vector3[] b)
    {
        if (a == null || b == null || a.Length != b.Length)
            return false;
        float tol2 = Tolerance * Tolerance;
        for (int i = 0; i < a.Length; i++)
            if ((a[i] - b[i]).sqrMagnitude > tol2)
                return false;
        return true;
    }

    static void Kill(Object o)
    {
        if (Application.isPlaying)
            Destroy(o);
        else
            DestroyImmediate(o);
    }
}