using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Splines;

#if UNITY_EDITOR
using UnityEditor;
#endif

// Строит меш дороги вдоль сплайна из SplineContainer (на этом же объекте или в поле Container).
//  - полотно дороги (материал 0 по умолчанию, либо префаб выбранного участка)
//  - если дорога выше земли: насыпь с откосами до террейна (материал откоса)
//  - если слишком высоко или над другой дорогой: мост с плитой, барьерами и опорами (материал бетона)
//  - поддерживает участки по узлам сплайна (startKnot .. endKnot) + участок по умолчанию
//  - единый нахлёст seamOverlap убирает щели между любыми участками и между списком и «По умолчанию»
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class RoadBuilder : MonoBehaviour
{
    [System.Serializable]
    public class RoadSection
    {
        public string name = "Biome";

        [Header("Узлы сплайна")]
        [Min(0)] public int startKnot = 0;
        [Tooltip("-1 = до конца сплайна")]
        public int endKnot = -1;

        [Header("Префаб участка (берёт Mesh и Materials из префаба)")]
        public GameObject prefab;

        [Header("Ширина и длина кусочка")]
        [Tooltip("0 = брать общую Road Width")]
        [Min(0f)] public float roadWidth = 0f;
        [Tooltip("Подгонять ширину префаба под ширину дороги")]
        public bool fitToRoadWidth = true;
        [Tooltip("Длина одного кусочка префаба вдоль дороги, м. 0 = брать длину меша префаба по Z")]
        [Min(0f)] public float pieceLength = 0f;
        [Tooltip("Деление каждого кусочка вдоль Z для плавного изгиба по сплайну")]
        [Range(2, 64)] public int bendSegments = 16;

        [Header("Высота и смещение по вертикали")]
        [Tooltip("Масштаб по высоте (Y)")]
        [Min(0.01f)] public float heightScale = 1f;
        [Tooltip("Смещение по вертикали (Y), м")]
        public float heightOffset = 0f;
    }

    public SplineContainer container;

    [Header("Участок по умолчанию")]
    public GameObject defaultPrefab;
    public bool defaultFitToRoadWidth = true;
    [Min(0f)] public float defaultPieceLength = 0f;
    [Range(2, 64)] public int defaultBendSegments = 16;
    [Min(0.01f)] public float defaultHeightScale = 1f;
    public float defaultHeightOffset = 0f;

    [Header("Участки по узлам сплайна")]
    public List<RoadSection> sections = new List<RoadSection>();

    [Header("Дорога")]
    [Min(4f)] public float roadWidth = 14f;
    [Min(0.5f)] public float sectionStep = 2.5f;
    [Tooltip("Длина одного повтора текстуры асфальта вдоль дороги, м")]
    [Min(0.1f)] public float roadTileLength = 1f;
    [Tooltip("Единый нахлёст для всех швов (между кусочками и между участками/по умолчанию), м")]
    [Min(0f)] public float seamOverlap = 0.05f;

    [Header("Виражи (наклон в поворотах)")]
    public bool banking = true;
    [Tooltip("Наклон в повороте радиусом 100 м, градусы. Чем круче поворот, тем больше наклон")]
    [Range(0f, 15f)] public float bankAtRadius100 = 6f;
    [Range(0f, 20f)] public float maxBank = 10f;
    [Tooltip("Насколько плавно наклон входит в поворот и выходит из него, м")]
    [Min(5f)] public float bankSmoothing = 40f;

    [Header("Материалы")]
    public Material roadMaterial;
    public Material concreteMaterial;
    public Material slopeMaterial;
    [Min(0.5f)] public float concreteTile = 4f;
    [Min(0.5f)] public float slopeTile = 4f;

    [Header("Земля")]
    [Tooltip("Если пусто, берётся активный Terrain. Если террейна нет, землёй считается высота Ground Level")]
    public Terrain terrain;
    public float groundLevel = 0f;
    [Tooltip("Для команды Snap Spline To Terrain: насколько дорога выше земли, м")]
    public float snapLift = 0.2f;

    [Header("Прокопка холма (кнопка в инспекторе)")]
    [Tooltip("Запас ровного дна выемки по бокам дороги, м")]
    [Min(0f)] public float carveShoulder = 1f;
    [Tooltip("Удалять деревья террейна, которые попали на дорогу")]
    public bool removeTreesOnRoad = true;

    [Header("Насыпь и откосы")]
    [Tooltip("Дорога выше земли меньше чем на столько, считается лежащей на земле, м")]
    [Min(0f)] public float embankmentMinGap = 0.2f;
    [Tooltip("Выше этого начинается мост вместо насыпи, м")]
    [Min(1f)] public float embankmentMaxHeight = 9f;
    [Tooltip("Крутизна откоса: метров по горизонтали на 1 м высоты")]
    [Min(0.5f)] public float slopeRatio = 1.5f;
    [Min(5f)] public float maxSlopeWidth = 60f;

    [Header("Мост")]
    [Min(0.3f)] public float deckThickness = 1.2f;
    [Min(0f)] public float barrierHeight = 0.9f;
    [Min(0.1f)] public float barrierWidth = 0.45f;
    [Tooltip("Мосты короче этого превращаются в насыпь (если не над другой дорогой), м")]
    [Min(10f)] public float minBridgeLength = 30f;
    [Tooltip("Насколько мост продлевается за пересечение с другой дорогой, м")]
    [Min(0f)] public float bridgeMargin = 15f;

    [Header("Опоры")]
    public bool pillars = true;
    [Min(8f)] public float pillarSpacing = 28f;
    [Min(0.3f)] public float pillarRadius = 1.1f;
    [Tooltip("Опоры ставятся только если под мостом больше этой высоты, м")]
    [Min(1f)] public float pillarMinHeight = 3f;
    [Tooltip("Поперечная балка-ригель на опоре. 0 в ширине = без ригеля")]
    [Min(0f)] public float capWidth = 7f;
    [Min(0f)] public float capHeight = 1.2f;
    [Min(0.5f)] public float capDepth = 2.4f;

    [Header("Прочее")]
    public bool autoRebuild = true;
    public bool addMeshCollider = true;

    [HideInInspector] public int selectedSectionIndex = -1;
    [HideInInspector] public float selectedRoadDistance = 0f;

    Mesh _mesh;
    bool _dirty;
    Terrain _terr;

    int _m;
    Vector3[] _pos, _fwd, _right, _rightH, _up, _edgeL, _edgeR;
    float[] _s;
    float[] _knotDists;
    int _knotCount;
    bool _closed;
    float _total;

    readonly List<Vector3> _v = new List<Vector3>();
    readonly List<Vector3> _n = new List<Vector3>();
    readonly List<Vector2> _uv = new List<Vector2>();
    readonly List<List<int>> _subTris = new List<List<int>>();
    readonly List<Material> _subMats = new List<Material>();
    readonly Dictionary<Material, int> _matToSub = new Dictionary<Material, int>();

    class SrcMeshData
    {
        public Vector3[] v;
        public Vector3[] n;
        public Vector2[] uv;
        public int[][] tris;
        public Bounds bounds;
        public int segments;
    }

    readonly Dictionary<Mesh, SrcMeshData> _srcCache = new Dictionary<Mesh, SrcMeshData>();

    // ------------------------------------------------------------------ жизненный цикл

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
            Rebuild();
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
        Rebuild();
    }
#endif

    // ------------------------------------------------------------------ земля

    float Ground(Vector3 w)
    {
        if (_terr != null)
            return _terr.SampleHeight(w) + _terr.GetPosition().y;
        return groundLevel;
    }

    Vector3 Contact(Vector3 edge, Vector3 outDir)
    {
        float gap0 = edge.y - Ground(edge);
        if (gap0 <= 0.01f)
            return edge;

        float step = Mathf.Max(0.5f, maxSlopeWidth / 120f);
        float prevD = 0f, prevDiff = gap0;
        for (float d = step; d <= maxSlopeWidth + 1e-3f; d += step)
        {
            Vector3 q = edge + outDir * d;
            float slopeY = edge.y - d / slopeRatio;
            float diff = slopeY - Ground(q);
            if (diff <= 0f)
            {
                float t = prevDiff / (prevDiff - diff);
                float dd = prevD + t * (d - prevD);
                Vector3 c = edge + outDir * dd;
                c.y = edge.y - dd / slopeRatio - 0.1f;
                return c;
            }
            prevD = d;
            prevDiff = diff;
        }
        Vector3 e = edge + outDir * maxSlopeWidth;
        e.y = edge.y - maxSlopeWidth / slopeRatio;
        return e;
    }

    // ------------------------------------------------------------------ участки по узлам

    float[] GetKnotDistances(Spline spline, float total)
    {
        int kc = spline.Count;
        var kd = new float[kc + 1];
        kd[0] = 0f;
        if (kc <= 1)
        {
            kd[kc] = total;
            return kd;
        }

        int segs = spline.Closed ? kc : kc - 1;
        const int steps = 24;
        float acc = 0f;
        Vector3 prev = transform.TransformPoint((Vector3)spline[0].Position);

        for (int k = 0; k < segs; k++)
        {
            kd[k] = acc;
            var curve = spline.GetCurve(k);
            for (int s = 1; s <= steps; s++)
            {
                Vector3 cur = transform.TransformPoint((Vector3)CurveUtility.EvaluatePosition(curve, (float)s / steps));
                acc += Vector3.Distance(prev, cur);
                prev = cur;
            }
        }
        kd[kc] = acc > 0.01f ? acc : total;
        if (!spline.Closed)
            kd[kc - 1] = kd[kc];
        return kd;
    }

    int SectionIndexAt(float dist, float[] knotDists, int knotCount, bool closed)
    {
        int hit = -1;
        int maxIdx = closed ? knotCount : Mathf.Max(0, knotCount - 1);
        for (int i = 0; i < sections.Count; i++)
        {
            RoadSection sec = sections[i];
            if (sec == null)
                continue;
            int a = Mathf.Clamp(sec.startKnot, 0, maxIdx);
            int b = sec.endKnot < 0 ? maxIdx : Mathf.Clamp(sec.endKnot, 0, maxIdx);
            float sa = knotDists[a];
            float sb = knotDists[b];

            if (sb >= sa)
            {
                if (dist >= sa - 1e-3f && dist <= sb + 1e-3f)
                    hit = i;
            }
            else if (closed)
            {
                if (dist >= sa - 1e-3f || dist <= sb + 1e-3f)
                    hit = i;
            }
        }
        return hit;
    }

    List<int> TriList(Material mat)
    {
        if (_subTris.Count == 0)
        {
            _subTris.Add(new List<int>());
            _subMats.Add(mat);
            if (mat != null)
                _matToSub[mat] = 0;
            return _subTris[0];
        }

        if (mat == null)
            return _subTris[0];

        if (_matToSub.TryGetValue(mat, out int idx))
            return _subTris[idx];

        idx = _subTris.Count;
        _matToSub[mat] = idx;
        _subTris.Add(new List<int>());
        _subMats.Add(mat);
        return _subTris[idx];
    }

    static bool ExtractPrefab(GameObject prefab, out Mesh mesh, out Material[] mats, out Vector3 localScale)
    {
        mesh = null;
        mats = null;
        localScale = Vector3.one;
        if (prefab == null)
            return false;

        var mf = prefab.GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null)
            return false;

        mesh = mf.sharedMesh;
        var mr = mf.GetComponent<MeshRenderer>();
        if (mr != null)
            mats = mr.sharedMaterials;

        localScale = mf.transform.lossyScale;
        return true;
    }

    // ------------------------------------------------------------------ сборка

    [ContextMenu("Rebuild Road")]
    public void Rebuild()
    {
        if (container == null)
            container = GetComponent<SplineContainer>();
        if (container == null || container.Splines.Count == 0)
            return;
        Spline spline = container.Spline;
        if (spline == null || spline.Count < 2)
            return;

        _terr = terrain != null ? terrain : Terrain.activeTerrain;

        float length = container.CalculateLength(0);
        if (length < 1f)
            return;
        bool closed = spline.Closed;
        _closed = closed;
        _knotCount = spline.Count;

        int N = Mathf.Clamp(Mathf.CeilToInt(length / sectionStep), 8, 20000);
        int M = N + 1;
        _m = M;

        _pos = new Vector3[M];
        _fwd = new Vector3[M];
        _right = new Vector3[M];
        _up = new Vector3[M];
        _rightH = new Vector3[M];
        _edgeL = new Vector3[M];
        _edgeR = new Vector3[M];
        _s = new float[M];

        for (int i = 0; i < M; i++)
        {
            container.Evaluate(0, (float)i / N, out var p, out var tan, out var upv);
            _pos[i] = (Vector3)p;
            if (i > 0)
                _s[i] = _s[i - 1] + Vector3.Distance(_pos[i], _pos[i - 1]);
        }
        _total = _s[M - 1];
        float avgStep = _total / (M - 1);

        _knotDists = GetKnotDistances(spline, _total);
        var secIdxAt = new int[M];
        for (int i = 0; i < M; i++)
            secIdxAt[i] = SectionIndexAt(_s[i], _knotDists, _knotCount, closed);

        for (int i = 0; i < M; i++)
        {
            int a = i > 0 ? i - 1 : (closed ? M - 2 : 0);
            int b = i < M - 1 ? i + 1 : (closed ? 1 : M - 1);
            Vector3 f = _pos[b] - _pos[a];
            if (f.sqrMagnitude < 1e-8f)
                f = i > 0 ? _fwd[i - 1] : Vector3.forward;
            f.Normalize();
            Vector3 r = Vector3.Cross(Vector3.up, f);
            if (r.sqrMagnitude < 1e-6f)
                r = Vector3.right;
            r.Normalize();
            _fwd[i] = f;
            _right[i] = r;
            _up[i] = Vector3.Cross(f, r).normalized;
            _rightH[i] = r;
        }

        // ---- виражи
        var bank = new float[M];
        if (banking && bankAtRadius100 > 0.01f)
        {
            int cycle = closed ? M - 1 : M;
            int kk = Mathf.Max(1, Mathf.RoundToInt(8f / avgStep));
            for (int i = 0; i < M; i++)
            {
                int a = i - kk, b = i + kk;
                if (closed)
                {
                    a = ((a % cycle) + cycle) % cycle;
                    b = b % cycle;
                }
                else
                {
                    a = Mathf.Max(0, a);
                    b = Mathf.Min(M - 1, b);
                }
                Vector3 f0 = _fwd[a]; f0.y = 0f;
                Vector3 f1 = _fwd[b]; f1.y = 0f;
                if (f0.sqrMagnitude < 1e-6f || f1.sqrMagnitude < 1e-6f)
                    continue;
                f0.Normalize();
                f1.Normalize();
                float turn = Mathf.Asin(Mathf.Clamp(Vector3.Cross(f0, f1).y, -1f, 1f));
                float arc = Mathf.Abs(_s[b] - _s[a]);
                if (closed && arc > _total * 0.5f)
                    arc = _total - arc;
                if (arc < 0.1f)
                    continue;
                bank[i] = Mathf.Clamp(bankAtRadius100 * 100f * (turn / arc), -maxBank, maxBank);
            }

            int sm = Mathf.Max(1, Mathf.RoundToInt(bankSmoothing / avgStep * 0.5f));
            var smoothed = new float[M];
            for (int i = 0; i < M; i++)
            {
                float sum = 0f;
                for (int j = -sm; j <= sm; j++)
                {
                    int q = i + j;
                    q = closed ? ((q % cycle) + cycle) % cycle : Mathf.Clamp(q, 0, M - 1);
                    sum += bank[q];
                }
                smoothed[i] = sum / (2 * sm + 1);
            }
            if (closed)
                smoothed[M - 1] = smoothed[0];
            bank = smoothed;
        }

        var widthAt = new float[M];
        for (int i = 0; i < M; i++)
        {
            RoadSection sc = secIdxAt[i] >= 0 ? sections[secIdxAt[i]] : null;
            float w = (sc != null && sc.roadWidth > 0.1f) ? sc.roadWidth : roadWidth;
            widthAt[i] = w;

            float phi = bank[i] * Mathf.Deg2Rad;
            Vector3 upB = _up[i] * Mathf.Cos(phi) + _rightH[i] * Mathf.Sin(phi);
            Vector3 rB = Vector3.Cross(upB, _fwd[i]).normalized;
            _right[i] = rB;
            _up[i] = Vector3.Cross(_fwd[i], rB).normalized;
            _edgeL[i] = _pos[i] - rB * (w * 0.5f);
            _edgeR[i] = _pos[i] + rB * (w * 0.5f);
        }

        // ---- высота дороги над землёй
        var gap = new float[M];
        var gapC = new float[M];
        var groundC = new float[M];
        for (int i = 0; i < M; i++)
        {
            float gl = Ground(_edgeL[i]);
            float gr = Ground(_edgeR[i]);
            groundC[i] = Ground(_pos[i]);
            gapC[i] = _pos[i].y - groundC[i];
            gap[i] = Mathf.Max(Mathf.Max(_edgeL[i].y - gl, _edgeR[i].y - gr), gapC[i]);
        }

        // ---- пересечения над другой дорогой
        var over = new bool[M];
        float minSep = 3f * roadWidth;
        float hw = roadWidth * 0.9f;
        for (int i = 0; i < M; i++)
        {
            for (int j = 0; j < M; j++)
            {
                if (i == j)
                    continue;
                float dsep = Mathf.Abs(_s[i] - _s[j]);
                if (closed)
                    dsep = Mathf.Min(dsep, _total - dsep);
                if (dsep < minSep)
                    continue;
                float dx = _pos[i].x - _pos[j].x;
                if (dx > hw || dx < -hw)
                    continue;
                float dz = _pos[i].z - _pos[j].z;
                if (dz > hw || dz < -hw)
                    continue;
                if (dx * dx + dz * dz < hw * hw && _pos[i].y - _pos[j].y > 1.5f)
                {
                    over[i] = true;
                    break;
                }
            }
        }
        int marginSteps = Mathf.CeilToInt(bridgeMargin / avgStep);
        bool[] nearOver = Dilate(over, marginSteps);
        bool[] noPillar = Dilate(over, marginSteps + Mathf.CeilToInt(10f / avgStep));

        // ---- режим по сечению: 0 земля, 1 насыпь, 2 мост
        var bridge = new bool[M];
        for (int i = 0; i < M; i++)
            bridge[i] = nearOver[i] || gap[i] > embankmentMaxHeight;

        int minLen = Mathf.CeilToInt(minBridgeLength / avgStep);
        var runS = new List<int>();
        var runE = new List<int>();

        var inv = new bool[M];
        for (int i = 0; i < M; i++)
            inv[i] = !bridge[i];
        Runs(inv, runS, runE);
        for (int k = 0; k < runS.Count; k++)
            if (runS[k] > 0 && runE[k] < M - 1 && runE[k] - runS[k] + 1 <= minLen / 2)
                for (int i = runS[k]; i <= runE[k]; i++)
                    bridge[i] = true;

        Runs(bridge, runS, runE);
        for (int k = 0; k < runS.Count; k++)
        {
            if (runE[k] - runS[k] + 1 >= minLen)
                continue;
            bool keep = false;
            for (int i = runS[k]; i <= runE[k]; i++)
                keep |= nearOver[i];
            if (!keep)
                for (int i = runS[k]; i <= runE[k]; i++)
                    bridge[i] = false;
        }

        var mode = new byte[M];
        for (int i = 0; i < M; i++)
            mode[i] = bridge[i] ? (byte)2 : (gap[i] > embankmentMinGap ? (byte)1 : (byte)0);

        var cl = new Vector3[M];
        var cr = new Vector3[M];
        for (int i = 0; i < M; i++)
        {
            if (mode[i] == 1)
            {
                cl[i] = Contact(_edgeL[i], -_rightH[i]);
                cr[i] = Contact(_edgeR[i], _rightH[i]);
            }
            else
            {
                cl[i] = _edgeL[i];
                cr[i] = _edgeR[i];
            }
        }

        // ---- геометрия
        _v.Clear();
        _n.Clear();
        _uv.Clear();
        _subTris.Clear();
        _subMats.Clear();
        _matToSub.Clear();

        List<int> triRoadDefault = TriList(roadMaterial);
        List<int> triConc = TriList(concreteMaterial);
        List<int> triSlope = TriList(slopeMaterial);

        var segStarts = new List<int>();
        var segEnds = new List<int>();
        int cur = 0;
        for (int i = 1; i < M; i++)
        {
            if (secIdxAt[i] != secIdxAt[cur])
            {
                segStarts.Add(cur);
                segEnds.Add(i);
                cur = i;
            }
        }
        segStarts.Add(cur);
        segEnds.Add(M - 1);

        float slopeUv = 1f / slopeTile;
        float concUv = 1f / concreteTile;
        bool hasCustomNormals = false;

        for (int segIdx = 0; segIdx < segStarts.Count; segIdx++)
        {
            int a = segStarts[segIdx];
            int b = segEnds[segIdx];
            if (b <= a)
                continue;

            int sIdx = secIdxAt[a];
            RoadSection sc = sIdx >= 0 ? sections[sIdx] : null;
            bool hasPrev = segIdx > 0;
            bool hasNext = segIdx < segStarts.Count - 1;

            GameObject activePrefab = sc != null ? sc.prefab : defaultPrefab;
            if (activePrefab != null &&
                ExtractPrefab(activePrefab, out Mesh pMesh, out Material[] pMats, out Vector3 pScale))
            {
                bool fitW = sc != null ? sc.fitToRoadWidth : defaultFitToRoadWidth;
                float pLen = sc != null ? sc.pieceLength : defaultPieceLength;
                int bSegs = sc != null ? sc.bendSegments : defaultBendSegments;
                float hSc = sc != null ? sc.heightScale : defaultHeightScale;
                float hOff = sc != null ? sc.heightOffset : defaultHeightOffset;
                float wSec = sc != null && sc.roadWidth > 0.1f ? sc.roadWidth : roadWidth;

                BendPrefabSegment(pMesh, pMats, pScale, a, b, hasPrev, hasNext, roadMaterial,
                                  wSec, fitW, pLen, seamOverlap, bSegs, hSc, hOff);
                hasCustomNormals = true;
            }
            else
            {
                float segLen = Mathf.Max(0.01f, _s[b] - _s[a]);
                float vTile = closed ? Mathf.Max(1f, Mathf.Round(segLen / roadTileLength)) : segLen / roadTileLength;
                float vScaleRoad = vTile / segLen;
                float hOff = sc != null ? sc.heightOffset : defaultHeightOffset;
                float hScale = sc != null ? Mathf.Max(0.01f, sc.heightScale) : Mathf.Max(0.01f, defaultHeightScale);
                Vector3 vShift = Vector3.up * hOff;

                Sweep(a, b, triRoadDefault, i =>
                {
                    Vector3 mid = _pos[i] + vShift;
                    float halfW = widthAt[i] * 0.5f;
                    Vector3 l = mid - _right[i] * halfW;
                    Vector3 r = mid + _right[i] * halfW;
                    return new[] { l, r };
                }, i => 1f / Mathf.Max(1f, widthAt[i]), vScaleRoad * hScale);
            }
        }

        // насыпь
        var starts = new List<int>();
        var ends = new List<int>();
        RunsOfMode(mode, 1, starts, ends);
        for (int k = 0; k < starts.Count; k++)
        {
            int a = starts[k], b = ends[k];
            if (b <= a)
                continue;
            Sweep(a, b, triSlope, i => new[] { cl[i], _edgeL[i] }, slopeUv, slopeUv);
            Sweep(a, b, triSlope, i => new[] { _edgeR[i], cr[i] }, slopeUv, slopeUv);
            Cap(triSlope, new[] { cl[a], _edgeL[a], _edgeR[a], cr[a] }, -_fwd[a], slopeUv);
            Cap(triSlope, new[] { cl[b], _edgeL[b], _edgeR[b], cr[b] }, _fwd[b], slopeUv);
        }

        // мосты
        Vector3 down = Vector3.down * deckThickness;
        float bw = barrierWidth;
        float bh = barrierHeight;
        RunsOfMode(mode, 2, starts, ends);
        for (int k = 0; k < starts.Count; k++)
        {
            int a = starts[k], b = ends[k];
            if (b <= a)
                continue;

            Sweep(a, b, triConc, i => new[] { _edgeR[i], _edgeR[i] + down, _edgeL[i] + down, _edgeL[i] }, concUv, concUv);
            Cap(triConc, new[] { _edgeR[a], _edgeR[a] + down, _edgeL[a] + down, _edgeL[a] }, -_fwd[a], concUv);
            Cap(triConc, new[] { _edgeR[b], _edgeR[b] + down, _edgeL[b] + down, _edgeL[b] }, _fwd[b], concUv);

            if (bh > 0.01f)
            {
                Sweep(a, b, triConc, i => BarrierRight(i, bw, bh), concUv, concUv);
                Sweep(a, b, triConc, i => BarrierLeft(i, bw, bh), concUv, concUv);
                Cap(triConc, BarrierRight(a, bw, bh), -_fwd[a], concUv);
                Cap(triConc, BarrierRight(b, bw, bh), _fwd[b], concUv);
                Cap(triConc, BarrierLeft(a, bw, bh), -_fwd[a], concUv);
                Cap(triConc, BarrierLeft(b, bw, bh), _fwd[b], concUv);
            }

            if (pillars)
            {
                for (int i = a + 1; i <= b; i++)
                {
                    if ((int)(_s[i] / pillarSpacing) == (int)(_s[i - 1] / pillarSpacing))
                        continue;
                    if (noPillar[i] || gapC[i] < pillarMinHeight)
                        continue;
                    AddPillar(i, groundC[i], triConc);
                }
            }
        }

        // ---- в меш
        for (int i = 0; i < _v.Count; i++)
            _v[i] = transform.InverseTransformPoint(_v[i]);

        if (_mesh == null)
            _mesh = new Mesh { name = "RoadMesh" };
        _mesh.Clear();
        _mesh.indexFormat = IndexFormat.UInt32;
        _mesh.SetVertices(_v);
        _mesh.SetUVs(0, _uv);
        _mesh.subMeshCount = _subTris.Count;
        for (int sm = 0; sm < _subTris.Count; sm++)
            _mesh.SetTriangles(_subTris[sm], sm);

        if (hasCustomNormals && _n.Count == _v.Count)
        {
            for (int i = 0; i < _n.Count; i++)
                _n[i] = transform.InverseTransformDirection(_n[i]).normalized;
            _mesh.SetNormals(_n);
        }
        else
        {
            _mesh.RecalculateNormals();
        }
        _mesh.RecalculateTangents();
        _mesh.RecalculateBounds();

        GetComponent<MeshFilter>().sharedMesh = _mesh;

        var mr = GetComponent<MeshRenderer>();
        mr.sharedMaterials = _subMats.ToArray();

        if (addMeshCollider)
        {
            var mc = GetComponent<MeshCollider>();
            if (mc == null)
                mc = gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = null;
            mc.sharedMesh = _mesh;
        }
    }

    void BendPrefabSegment(Mesh m, Material[] pMats, Vector3 pScale, int aSeg, int bSeg,
                           bool hasPrevSeg, bool hasNextSeg, Material fallbackMat,
                           float targetWidth, bool fitToW, float customPieceLen, float overlapLen,
                           int bendSegs, float hScale, float yOff)
    {
        float meshLenZ = Mathf.Max(1e-4f, m.bounds.size.z);
        float pieceLen = customPieceLen > 0.05f ? customPieceLen : (meshLenZ * Mathf.Abs(pScale.z));
        if (pieceLen < 0.05f)
            return;

        float sStart = _s[aSeg];
        float sEnd = _s[bSeg];
        float segLen = sEnd - sStart;
        if (segLen < 0.1f)
            return;

        SrcMeshData src = GetSrcMesh(m, Mathf.Max(2, bendSegs));
        int count = Mathf.Max(1, Mathf.RoundToInt(segLen / pieceLen));
        float stepLen = segLen / count;
        float overlap = Mathf.Min(overlapLen, stepLen * 0.45f);
        float minZ = src.bounds.min.z;
        float lenZ = Mathf.Max(1e-4f, src.bounds.size.z);

        float meshWidth = Mathf.Max(1e-4f, src.bounds.size.x * Mathf.Abs(pScale.x));
        float scaleX = fitToW ? (targetWidth / meshWidth) : pScale.x;
        float scaleY = pScale.y * Mathf.Max(0.01f, hScale);

        var smTargets = new List<int>[src.tris.Length];
        for (int sm = 0; sm < src.tris.Length; sm++)
        {
            Material mat = (pMats != null && sm < pMats.Length && pMats[sm] != null)
                ? pMats[sm]
                : fallbackMat;
            smTargets[sm] = TriList(mat);
        }

        for (int pIdx = 0; pIdx < count; pIdx++)
        {
            bool extendStart = (pIdx > 0) || hasPrevSeg;
            bool extendEnd = (pIdx < count - 1) || hasNextSeg;

            float raw0 = sStart + pIdx * stepLen;
            float raw1 = sStart + (pIdx + 1) * stepLen;
            float p0 = raw0 - (extendStart ? overlap * 0.5f : 0f);
            float p1 = raw1 + (extendEnd ? overlap * 0.5f : 0f);

            int baseV = _v.Count;

            for (int j = 0; j < src.v.Length; j++)
            {
                Vector3 v = src.v[j];
                float t = Mathf.Clamp01((v.z - minZ) / lenZ);
                float dist = Mathf.Lerp(p0, p1, t);

                SampleAtS(dist, 0, _m - 1, out Vector3 pos, out Vector3 right, out Vector3 up, out Vector3 fwd);
                Vector3 worldPt = pos + right * (v.x * scaleX) + up * (v.y * scaleY + yOff);
                _v.Add(worldPt);

                Vector3 sn = src.n[j];
                Vector3 wn = (right * (sn.x / Mathf.Max(1e-4f, Mathf.Abs(scaleX)))
                            + up * (sn.y / Mathf.Max(1e-4f, Mathf.Abs(scaleY)))
                            + fwd * sn.z).normalized;
                _n.Add(wn);

                _uv.Add(src.uv != null && j < src.uv.Length ? src.uv[j] : Vector2.zero);
            }

            for (int sm = 0; sm < src.tris.Length; sm++)
            {
                int[] t = src.tris[sm];
                List<int> dst = smTargets[sm];
                for (int k = 0; k < t.Length; k++)
                    dst.Add(baseV + t[k]);
            }
        }
    }

    void SampleAtS(float dist, int aSeg, int bSeg, out Vector3 pos, out Vector3 right, out Vector3 up, out Vector3 fwd)
    {
        if (dist <= _s[aSeg])
        {
            pos = _pos[aSeg]; right = _right[aSeg]; up = _up[aSeg]; fwd = _fwd[aSeg];
            return;
        }
        if (dist >= _s[bSeg])
        {
            pos = _pos[bSeg]; right = _right[bSeg]; up = _up[bSeg]; fwd = _fwd[bSeg];
            return;
        }

        int lo = aSeg, hi = bSeg;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) >> 1;
            if (_s[mid] <= dist) lo = mid;
            else hi = mid;
        }

        float span = Mathf.Max(1e-5f, _s[hi] - _s[lo]);
        float t = Mathf.Clamp01((dist - _s[lo]) / span);
        pos = Vector3.Lerp(_pos[lo], _pos[hi], t);
        right = Vector3.Lerp(_right[lo], _right[hi], t).normalized;
        up = Vector3.Lerp(_up[lo], _up[hi], t).normalized;
        fwd = Vector3.Lerp(_fwd[lo], _fwd[hi], t).normalized;
    }

    SrcMeshData GetSrcMesh(Mesh m, int segments)
    {
        if (_srcCache.TryGetValue(m, out SrcMeshData d) && d.segments == segments)
            return d;

        Bounds b = m.bounds;
        float maxDz = Mathf.Max(0.01f, b.size.z / segments) * 1.001f;

        var V = new List<Vector3>(m.vertices);
        int n0 = V.Count;
        Vector3[] sn = m.normals;
        var N = sn != null && sn.Length == n0 ? new List<Vector3>(sn) : new List<Vector3>(new Vector3[n0]);
        if (sn == null || sn.Length != n0)
        {
            for (int i = 0; i < n0; i++)
                N[i] = Vector3.up;
        }
        Vector2[] suv = m.uv;
        var UV = suv != null && suv.Length == n0 ? new List<Vector2>(suv) : null;

        var mids = new Dictionary<long, int>();
        int Mid(int a, int c)
        {
            long key = a < c ? ((long)a << 32) | (uint)c : ((long)c << 32) | (uint)a;
            if (mids.TryGetValue(key, out int idx))
                return idx;
            idx = V.Count;
            V.Add((V[a] + V[c]) * 0.5f);
            N.Add((N[a] + N[c]).normalized);
            if (UV != null) UV.Add((UV[a] + UV[c]) * 0.5f);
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
                if (mx <= maxDz || V.Count > 1500000)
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

        d = new SrcMeshData
        {
            v = V.ToArray(),
            n = N.ToArray(),
            uv = UV?.ToArray(),
            tris = tris,
            bounds = b,
            segments = segments
        };
        _srcCache[m] = d;
        return d;
    }

    Vector3[] BarrierRight(int i, float bw, float bh)
    {
        Vector3 inner = _edgeR[i] - _right[i] * bw;
        return new[] { inner, inner + Vector3.up * bh, _edgeR[i] + Vector3.up * bh, _edgeR[i] };
    }

    Vector3[] BarrierLeft(int i, float bw, float bh)
    {
        Vector3 inner = _edgeL[i] + _right[i] * bw;
        return new[] { _edgeL[i], _edgeL[i] + Vector3.up * bh, inner + Vector3.up * bh, inner };
    }

    // ------------------------------------------------------------------ примитивы

    void Sweep(int a, int b, List<int> tris, System.Func<int, Vector3[]> prof,
               System.Func<int, float> uScaleAt, float vScale)
    {
        int segCount = prof(a).Length - 1;
        int rows = b - a + 1;
        int baseV = _v.Count;

        for (int i = a; i <= b; i++)
        {
            Vector3[] p = prof(i);
            float u = 0f;
            float uScale = uScaleAt(i);
            float v = _s[i] * vScale;
            for (int k = 0; k < segCount; k++)
            {
                _v.Add(p[k]);
                _n.Add(Vector3.up);
                _uv.Add(new Vector2(u, v));
                u += Vector3.Distance(p[k], p[k + 1]) * uScale;
                _v.Add(p[k + 1]);
                _n.Add(Vector3.up);
                _uv.Add(new Vector2(u, v));
            }
        }

        int rowSize = segCount * 2;
        for (int r = 0; r < rows - 1; r++)
        {
            for (int k = 0; k < segCount; k++)
            {
                int A = baseV + r * rowSize + 2 * k;
                int B = A + 1;
                int D = A + rowSize;
                int C = D + 1;
                tris.Add(A); tris.Add(D); tris.Add(C);
                tris.Add(A); tris.Add(C); tris.Add(B);
            }
        }
    }

    void Sweep(int a, int b, List<int> tris, System.Func<int, Vector3[]> prof, float uScale, float vScale)
    {
        Sweep(a, b, tris, prof, _ => uScale, vScale);
    }

    void Cap(List<int> tris, Vector3[] poly, Vector3 outward, float uvScale)
    {
        int n = poly.Length;
        if (n < 3)
            return;
        int baseV = _v.Count;
        Vector3 axisR = Vector3.Cross(Vector3.up, outward);
        if (axisR.sqrMagnitude < 1e-6f)
            axisR = Vector3.right;
        axisR.Normalize();
        for (int k = 0; k < n; k++)
        {
            _v.Add(poly[k]);
            _n.Add(outward.normalized);
            _uv.Add(new Vector2(Vector3.Dot(poly[k], axisR) * uvScale, poly[k].y * uvScale));
        }
        Vector3 area = Vector3.zero;
        for (int k = 1; k < n - 1; k++)
            area += Vector3.Cross(poly[k] - poly[0], poly[k + 1] - poly[0]);
        bool flip = Vector3.Dot(area, outward) < 0f;
        for (int k = 1; k < n - 1; k++)
        {
            if (!flip)
            {
                tris.Add(baseV); tris.Add(baseV + k); tris.Add(baseV + k + 1);
            }
            else
            {
                tris.Add(baseV); tris.Add(baseV + k + 1); tris.Add(baseV + k);
            }
        }
    }

    void Box(Vector3 c, Vector3 ax, Vector3 ay, Vector3 az, Vector3 half, List<int> triConc)
    {
        Vector3[] axes = { ax, ay, az };
        float[] h = { half.x, half.y, half.z };
        for (int a = 0; a < 3; a++)
        {
            for (int sg = -1; sg <= 1; sg += 2)
            {
                Vector3 n = axes[a] * sg;
                Vector3 u = axes[(a + 1) % 3];
                Vector3 v = axes[(a + 2) % 3];
                float hu = h[(a + 1) % 3];
                float hv = h[(a + 2) % 3];
                Vector3 fc = c + n * h[a];
                Cap(triConc, new[]
                {
                    fc - u * hu - v * hv,
                    fc + u * hu - v * hv,
                    fc + u * hu + v * hv,
                    fc - u * hu + v * hv
                }, n, 1f / concreteTile);
            }
        }
    }

    void Cylinder(Vector3 bottom, float height, float radius, int sides, List<int> triConc)
    {
        int baseV = _v.Count;
        float circ = 2f * Mathf.PI * radius;
        for (int k = 0; k <= sides; k++)
        {
            float ang = 2f * Mathf.PI * k / sides;
            Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            Vector3 off = dir * radius;
            float u = (float)k / sides * circ / concreteTile;
            _v.Add(bottom + off);
            _n.Add(dir);
            _uv.Add(new Vector2(u, 0f));
            _v.Add(bottom + off + Vector3.up * height);
            _n.Add(dir);
            _uv.Add(new Vector2(u, height / concreteTile));
        }
        for (int k = 0; k < sides; k++)
        {
            int b0 = baseV + 2 * k;
            int t0 = b0 + 1;
            int b1 = b0 + 2;
            int t1 = b0 + 3;
            triConc.Add(b0); triConc.Add(t0); triConc.Add(t1);
            triConc.Add(b0); triConc.Add(t1); triConc.Add(b1);
        }
    }

    void AddPillar(int i, float ground, List<int> triConc)
    {
        Vector3 c = _pos[i];
        float top = c.y - deckThickness;
        float bottom = ground - 0.5f;
        float height = top - bottom;
        if (height < 0.5f)
            return;

        Cylinder(new Vector3(c.x, bottom, c.z), height, pillarRadius, 12, triConc);

        if (capWidth > 0.01f && capHeight > 0.01f)
        {
            Vector3 fh = new Vector3(_fwd[i].x, 0f, _fwd[i].z);
            if (fh.sqrMagnitude < 1e-6f)
                fh = Vector3.forward;
            fh.Normalize();
            Box(new Vector3(c.x, top - capHeight * 0.5f, c.z), _rightH[i], Vector3.up, fh,
                new Vector3(capWidth * 0.5f, capHeight * 0.5f, capDepth * 0.5f), triConc);
        }
    }

    // ------------------------------------------------------------------ служебное

    static void Runs(bool[] f, List<int> starts, List<int> ends)
    {
        starts.Clear();
        ends.Clear();
        int i = 0;
        while (i < f.Length)
        {
            if (!f[i])
            {
                i++;
                continue;
            }
            int j = i;
            while (j + 1 < f.Length && f[j + 1])
                j++;
            starts.Add(i);
            ends.Add(j);
            i = j + 1;
        }
    }

    static void RunsOfMode(byte[] mode, byte value, List<int> starts, List<int> ends)
    {
        var f = new bool[mode.Length];
        for (int i = 0; i < mode.Length; i++)
            f[i] = mode[i] == value;
        Runs(f, starts, ends);
    }

    static bool[] Dilate(bool[] src, int r)
    {
        var res = new bool[src.Length];
        for (int i = 0; i < src.Length; i++)
        {
            if (!src[i])
                continue;
            int a = Mathf.Max(0, i - r);
            int b = Mathf.Min(src.Length - 1, i + r);
            for (int j = a; j <= b; j++)
                res[j] = true;
        }
        return res;
    }

    // ------------------------------------------------------------------ команды из меню компонента

    [ContextMenu("Snap Spline To Terrain")]
    public void SnapSplineToTerrain()
    {
        if (container == null)
            container = GetComponent<SplineContainer>();
        if (container == null)
            return;
        _terr = terrain != null ? terrain : Terrain.activeTerrain;

#if UNITY_EDITOR
        Undo.RecordObject(container, "Snap Spline To Terrain");
#endif
        Spline spline = container.Spline;
        for (int i = 0; i < spline.Count; i++)
        {
            BezierKnot k = spline[i];
            Vector3 w = container.transform.TransformPoint((Vector3)k.Position);
            w.y = Ground(w) + snapLift;
            k.Position = container.transform.InverseTransformPoint(w);
            spline[i] = k;
        }
#if UNITY_EDITOR
        EditorUtility.SetDirty(container);
#endif
    }

    [ContextMenu("Carve Terrain Under Road")]
    public void CarveTerrain()
    {
        if (container == null)
            container = GetComponent<SplineContainer>();
        Terrain t = terrain != null ? terrain : Terrain.activeTerrain;
        if (container == null || t == null)
        {
            Debug.LogWarning("RoadBuilder: нужен SplineContainer и Terrain.", this);
            return;
        }

        TerrainData td = t.terrainData;
        int res = td.heightmapResolution;
        Vector3 tp = t.GetPosition();
        Vector3 size = td.size;
        float[,] hm = td.GetHeights(0, 0, res, res);
#if UNITY_EDITOR
        string backupPath = BackupPath(td);
        if (File.Exists(backupPath))
        {
            float[,] orig = ReadBackup(backupPath, res);
            if (orig != null)
                hm = orig;
        }
        else
            SaveBackup(backupPath, hm);
#endif
        float cell = Mathf.Min(size.x, size.z) / (res - 1);
        float step = Mathf.Max(0.3f, cell * 0.7f);
        float length = container.CalculateLength(0);
        int steps = Mathf.CeilToInt(length / step);
        float half = roadWidth * 0.5f + carveShoulder;
        float reach = maxSlopeWidth;
        var roadPts = new List<Vector3>();
        int pickEvery = Mathf.Max(1, Mathf.RoundToInt(2f / step));

#if UNITY_EDITOR
        Undo.RegisterCompleteObjectUndo(td, "Carve Terrain Under Road");
#endif
        for (int i = 0; i <= steps; i++)
        {
            float tt = Mathf.Min(1f, (float)i / steps);
            container.Evaluate(0, tt, out var p, out var tan, out var upv);
            Vector3 pos = (Vector3)p;
            if (i % pickEvery == 0)
                roadPts.Add(pos);
            Vector3 f = (Vector3)tan;
            Vector3 right = new Vector3(f.z, 0f, -f.x);
            if (right.sqrMagnitude < 1e-8f)
                continue;
            right.Normalize();
            float roadY = pos.y - 0.3f;

            for (float lat = -(half + reach); lat <= half + reach; lat += step)
            {
                float ad = Mathf.Abs(lat);
                float allowed = ad <= half ? roadY : roadY + (ad - half) / slopeRatio;
                Vector3 w = pos + right * lat;
                int ix = Mathf.RoundToInt((w.x - tp.x) / size.x * (res - 1));
                int iz = Mathf.RoundToInt((w.z - tp.z) / size.z * (res - 1));
                if (ix < 0 || iz < 0 || ix >= res || iz >= res)
                    continue;
                float hn = Mathf.Max(0f, (allowed - tp.y) / size.y);
                if (hn < hm[iz, ix])
                    hm[iz, ix] = hn;
            }
        }
        td.SetHeights(0, 0, hm);

        if (removeTreesOnRoad && td.treeInstances.Length > 0)
        {
            float clear = half + 2f;
            float clear2 = clear * clear;
            TreeInstance[] trees = td.treeInstances;
            var keepTrees = new List<TreeInstance>(trees.Length);
            foreach (TreeInstance ti in trees)
            {
                float wx = tp.x + ti.position.x * size.x;
                float wz = tp.z + ti.position.z * size.z;
                bool onRoad = false;
                for (int k = 0; k < roadPts.Count && !onRoad; k++)
                {
                    float dx = roadPts[k].x - wx;
                    if (dx > clear || dx < -clear)
                        continue;
                    float dz = roadPts[k].z - wz;
                    if (dx * dx + dz * dz < clear2)
                        onRoad = true;
                }
                if (!onRoad)
                    keepTrees.Add(ti);
            }
            if (keepTrees.Count != trees.Length)
                td.treeInstances = keepTrees.ToArray();
        }

        RequestRebuild();
    }

    [ContextMenu("Restore Terrain From Backup")]
    public void RestoreTerrain()
    {
#if UNITY_EDITOR
        Terrain t = terrain != null ? terrain : Terrain.activeTerrain;
        if (t == null)
            return;
        TerrainData td = t.terrainData;
        string bp = BackupPath(td);
        if (!File.Exists(bp))
        {
            Debug.LogWarning("RoadBuilder: резервной копии рельефа нет, сначала прокопай холм.", this);
            return;
        }
        float[,] orig = ReadBackup(bp, td.heightmapResolution);
        if (orig == null)
            return;
        Undo.RegisterCompleteObjectUndo(td, "Restore Terrain");
        td.SetHeights(0, 0, orig);
        RequestRebuild();
#endif
    }

    [ContextMenu("Forget Terrain Backup")]
    public void ForgetTerrainBackup()
    {
#if UNITY_EDITOR
        Terrain t = terrain != null ? terrain : Terrain.activeTerrain;
        if (t == null)
            return;
        string bp = BackupPath(t.terrainData);
        if (File.Exists(bp))
            AssetDatabase.DeleteAsset(bp);
#endif
    }

#if UNITY_EDITOR
    static string BackupPath(TerrainData td)
    {
        return "Assets/" + td.name + "_heights_backup.bytes";
    }

    static void SaveBackup(string path, float[,] hm)
    {
        var bytes = new byte[hm.Length * sizeof(float)];
        System.Buffer.BlockCopy(hm, 0, bytes, 0, bytes.Length);
        File.WriteAllBytes(path, bytes);
        AssetDatabase.Refresh();
    }

    static float[,] ReadBackup(string path, int res)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length != res * res * sizeof(float))
        {
            Debug.LogWarning("RoadBuilder: резервная копия не подходит к этому террейну (другое разрешение). " +
                             "Нажми «Забыть резервную копию».");
            return null;
        }
        var hm = new float[res, res];
        System.Buffer.BlockCopy(bytes, 0, hm, 0, bytes.Length);
        return hm;
    }

    // ------------------------------------------------------------------ инспектор и Scene View

    [CustomEditor(typeof(RoadBuilder))]
    class RoadBuilderEditor : Editor
    {
        const float HeightStep = 0.1f;

        void AdjustHeight(RoadBuilder rb, float delta)
        {
            Undo.RecordObject(rb, "Adjust Road Height Offset");
            if (rb.selectedSectionIndex >= 0 && rb.selectedSectionIndex < rb.sections.Count)
                rb.sections[rb.selectedSectionIndex].heightOffset += delta;
            else
                rb.defaultHeightOffset += delta;
            EditorUtility.SetDirty(rb);
            rb.RequestRebuild();
            SceneView.RepaintAll();
        }

        void ReplaceClickedSpotWithSection(RoadBuilder rb, int targetSectionIdx)
        {
            if (rb._knotDists == null || rb._knotDists.Length == 0 || rb._knotCount < 2)
                return;

            int maxK = rb._closed ? rb._knotCount : Mathf.Max(0, rb._knotCount - 1);
            int nearestK = 0;
            float bestD = float.MaxValue;
            for (int k = 0; k <= maxK && k < rb._knotDists.Length; k++)
            {
                float d = Mathf.Abs(rb._knotDists[k] - rb.selectedRoadDistance);
                if (d < bestD)
                {
                    bestD = d;
                    nearestK = k;
                }
            }

            Undo.RecordObject(rb, "Replace Road Section");
            if (targetSectionIdx < 0)
            {
                for (int i = rb.sections.Count - 1; i >= 0; i--)
                {
                    var s = rb.sections[i];
                    int a = Mathf.Clamp(s.startKnot, 0, maxK);
                    int b = s.endKnot < 0 ? maxK : Mathf.Clamp(s.endKnot, 0, maxK);
                    if (nearestK >= a && nearestK <= b)
                        rb.sections.RemoveAt(i);
                }
                rb.selectedSectionIndex = -1;
            }
            else if (targetSectionIdx < rb.sections.Count)
            {
                var template = rb.sections[targetSectionIdx];
                int endK = Mathf.Min(maxK, nearestK + 1);
                rb.sections.Add(new RoadSection
                {
                    name = template.name,
                    startKnot = nearestK,
                    endKnot = endK,
                    prefab = template.prefab,
                    roadWidth = template.roadWidth,
                    fitToRoadWidth = template.fitToRoadWidth,
                    pieceLength = template.pieceLength,
                    bendSegments = template.bendSegments,
                    heightScale = template.heightScale,
                    heightOffset = template.heightOffset
                });
                rb.selectedSectionIndex = rb.sections.Count - 1;
            }

            EditorUtility.SetDirty(rb);
            rb.RequestRebuild();
            SceneView.RepaintAll();
        }

        public override void OnInspectorGUI()
        {
            var rb = (RoadBuilder)target;

            string curName = (rb.selectedSectionIndex >= 0 && rb.selectedSectionIndex < rb.sections.Count)
                ? $"[{rb.selectedSectionIndex}] {rb.sections[rb.selectedSectionIndex].name}"
                : "По умолчанию";
            float curOffset = (rb.selectedSectionIndex >= 0 && rb.selectedSectionIndex < rb.sections.Count)
                ? rb.sections[rb.selectedSectionIndex].heightOffset
                : rb.defaultHeightOffset;

            EditorGUILayout.HelpBox(
                $"Выбрано: {curName} | Смещение Y: {curOffset:0.##} м\n" +
                "Сцена: ЛКМ по участку — выбор и замена | ↑/↓ или зелёная стрелка — смещение по высоте.",
                MessageType.Info);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("↑ Выше (+0.1)"))
                AdjustHeight(rb, HeightStep);
            if (GUILayout.Button("↓ Ниже (-0.1)"))
                AdjustHeight(rb, -HeightStep);
            if (GUILayout.Button("Участок по умолчанию"))
            {
                Undo.RecordObject(rb, "Select Default Section");
                rb.selectedSectionIndex = -1;
                EditorUtility.SetDirty(rb);
                SceneView.RepaintAll();
            }
            EditorGUILayout.EndHorizontal();

            DrawDefaultInspector();
        }

        void OnSceneGUI()
        {
            var rb = (RoadBuilder)target;
            if (rb == null || rb._pos == null || rb._pos.Length < 2)
                return;

            Event e = Event.current;

            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.UpArrow || e.keyCode == KeyCode.DownArrow))
            {
                float step = e.shift ? 0.5f : HeightStep;
                AdjustHeight(rb, e.keyCode == KeyCode.UpArrow ? step : -step);
                e.Use();
            }

            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && !e.shift)
            {
                Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
                float bestD = float.MaxValue;
                int bestIdx = -1;
                float bestDistAlong = rb.selectedRoadDistance;
                float thresh = Mathf.Max(4f, rb.roadWidth * 0.65f);

                for (int i = 0; i < rb._pos.Length; i++)
                {
                    float d = HandleUtility.DistancePointLine(rb._pos[i], ray.origin, ray.origin + ray.direction * 1000f);
                    if (d < thresh && d < bestD)
                    {
                        bestD = d;
                        bestIdx = i;
                        bestDistAlong = rb._s[i];
                    }
                }

                if (bestIdx >= 0)
                {
                    Undo.RecordObject(rb, "Select Road Spot");
                    rb.selectedRoadDistance = bestDistAlong;
                    rb.selectedSectionIndex = rb.SectionIndexAt(bestDistAlong, rb._knotDists, rb._knotCount, rb._closed);
                    EditorUtility.SetDirty(rb);
                    SceneView.RepaintAll();
                }
            }

            float activeOffset = (rb.selectedSectionIndex >= 0 && rb.selectedSectionIndex < rb.sections.Count)
                ? rb.sections[rb.selectedSectionIndex].heightOffset
                : rb.defaultHeightOffset;

            rb.SampleAtS(rb.selectedRoadDistance, 0, rb._m - 1, out Vector3 spotPos, out _, out _, out _);
            Vector3 handlePos = spotPos + Vector3.up * activeOffset;

            Handles.color = new Color(1f, 0.78f, 0.1f, 1f);
            Handles.DrawWireDisc(spotPos, Vector3.up, rb.roadWidth * 0.45f);

            EditorGUI.BeginChangeCheck();
            float size = HandleUtility.GetHandleSize(handlePos) * 1.1f;
            Handles.color = Color.green;
            Vector3 moved = Handles.Slider(handlePos, Vector3.up, size, Handles.ArrowHandleCap, 0.05f);
            if (EditorGUI.EndChangeCheck())
            {
                AdjustHeight(rb, moved.y - handlePos.y);
            }

            Handles.BeginGUI();
            GUILayout.BeginArea(new Rect(12, 12, 260, 220), EditorStyles.helpBox);
            string label = (rb.selectedSectionIndex >= 0 && rb.selectedSectionIndex < rb.sections.Count)
                ? $"Участок: [{rb.selectedSectionIndex}] {rb.sections[rb.selectedSectionIndex].name}"
                : "Участок: По умолчанию";
            GUILayout.Label(label, EditorStyles.boldLabel);
            GUILayout.Label($"Высота (Y): {activeOffset:0.##} м  (↑ / ↓)", EditorStyles.miniLabel);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("↑ Выше")) AdjustHeight(rb, HeightStep);
            if (GUILayout.Button("↓ Ниже")) AdjustHeight(rb, -HeightStep);
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.Label("Заменить выбранное место на:", EditorStyles.miniLabel);

            if (GUILayout.Button("По умолчанию"))
                ReplaceClickedSpotWithSection(rb, -1);

            for (int i = 0; i < rb.sections.Count; i++)
            {
                var sec = rb.sections[i];
                if (sec == null) continue;
                if (GUILayout.Button($"[{i}] {sec.name}"))
                    ReplaceClickedSpotWithSection(rb, i);
            }

            GUILayout.EndArea();
            Handles.EndGUI();
        }
    }
#endif
}