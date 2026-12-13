using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Splines;

#if UNITY_EDITOR
using UnityEditor;
#endif

// Строит меш дороги вдоль сплайна из SplineContainer (на этом же объекте или в поле Container).
//
// Генерация кусочков:
//  - defaultPrefab ВСЕГДА заполняет всю длину региона (плиткой).
//  - defaultLength — длина одной плитки default (0 = из стыковочных кубов).
//  - Специальные кусочки из списка региона ВСТАВЛЯЮТСЯ поверх default.
//  - Count = сколько одиночных экземпляров поставить (1 = один кусок, 2 = два и т.д.).
//  - consecutive = true → специальные идут пачкой друг за другом;
//    consecutive = false → каждый экземпляр разбрасывается случайно по региону (Seed).
//  - Filler больше почти не нужен (оставлен для совместимости).
//
// Стыки (как пазл) + высота:
//  - В префабе объект Joints с двумя кубами (можно вложенными глубже).
//  - Кубы ищутся рекурсивно, сортируются по Z: первый = начало, последний = конец.
//  - Верхние грани кубов соседних кусочков ставятся на jointTop — стык не ломается.
//  - jointHeight > 0 → единый масштаб высоты для ВСЕХ кусочков
//    (применяется от верхней грани куба вниз, стык остаётся на месте).
//  - jointHeight = 0 → высота как в префабе.
//  - Ширина кубов масштабируется до roadWidth.
//
// Остальное:
//  - если дорога выше земли: насыпь с откосами до террейна
//  - если слишком высоко или над другой дорогой: мост с плитой, барьерами и опорами
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class RoadBuilder : MonoBehaviour
{
    [System.Serializable]
    public class RoadPiece
    {
        public GameObject prefab;
        [Tooltip("Сколько одиночных экземпляров поставить в регионе. 1 = один кусок, 2 = два и т.д. (не растягивается)")]
        [Min(1)] public int count = 1;
        [Tooltip("Длина кусочка вдоль дороги, м. 0 = расстояние между внешними гранями стыковочных кубов")]
        [Min(0f)] public float length = 0f;
        [Tooltip("Устаревшее. DefaultPrefab теперь всегда заполняет всё. Filler можно не использовать.")]
        public bool filler = false;
    }

    [System.Serializable]
    public class RoadRegion
    {
        public string name = "Регион";
        [Tooltip("Если true — кусочки идут в порядке списка (друг за другом). Если false — случайный разброс (Фишер–Йейтс)")]
        public bool consecutive = false;
        public List<RoadPiece> pieces = new List<RoadPiece>();
    }

    public SplineContainer container;

    [Header("Регионы (делят дорогу на равные части по порядку)")]
    public List<RoadRegion> regions = new List<RoadRegion>();
    [Tooltip("Префаб-заполнитель. Им плитками закрывается вся длина региона")]
    public GameObject defaultPrefab;
    [Tooltip("Длина одного default-кусочка, м. 0 = взять из стыковочных кубов префаба")]
    [Min(0f)] public float defaultLength = 0f;
    [Tooltip("Сид случайной раскладки. Тот же сид = та же дорога")]
    public int seed = 12345;
    [Tooltip("Деление каждого кусочка вдоль Z для плавного изгиба по сплайну")]
    [Range(2, 64)] public int bendSegments = 16;

    [Header("Стыки")]
    [Tooltip("Имя вложенного объекта в префабе, внутри которого лежат 2 стыковочных куба")]
    public string jointsChildName = "Joints";
    [Tooltip("Где верх стыковочного куба относительно линии сплайна, м")]
    public float jointTop = 0f;
    [Tooltip("Целевая высота стыка (от низа до верха куба), м. 0 = не масштабировать высоту. " +
             "Одинаковый масштаб для всех кусочков. Стык (верх кубов) не сдвигается.")]
    [Min(0f)] public float jointHeight = 0f;

    [Header("Дорога")]
    [Min(4f)] public float roadWidth = 14f;
    [Min(0.5f)] public float sectionStep = 2.5f;
    [Tooltip("Длина одного повтора текстуры асфальта вдоль дороги, м (для простого асфальта)")]
    [Min(0.1f)] public float roadTileLength = 1f;
    [Tooltip("Нахлёст на каждом шве между кусочками, м")]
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

    Mesh _mesh;
    bool _dirty;
    Terrain _terr;

    int _m;
    Vector3[] _pos, _fwd, _right, _rightH, _up, _edgeL, _edgeR;
    float[] _s;
    float[] _regionS;
    bool _closed;
    float _total;

    readonly List<Vector3> _v = new List<Vector3>();
    readonly List<Vector3> _n = new List<Vector3>();
    readonly List<Vector2> _uv = new List<Vector2>();
    readonly List<List<int>> _subTris = new List<List<int>>();
    readonly List<Material> _subMats = new List<Material>();
    readonly Dictionary<Material, int> _matToSub = new Dictionary<Material, int>();
    readonly List<Vector2Int> _customNormalRanges = new List<Vector2Int>();

    class SrcMeshData
    {
        public Vector3[] v;
        public Vector3[] n;
        public Vector2[] uv;
        public int[][] tris;
        public int segments;
    }

    // Данные префаба кусочка: меш и полосы стыка (в локальных координатах меша)
    class PieceInfo
    {
        public Mesh mesh;
        public Material[] mats;
        public bool hasJoints;
        public float zStart, zEnd;          // внешние грани кубов вдоль Z
        public float sBot, sTop, sW;        // куб начала: низ, верх, ширина
        public float eBot, eTop, eW;        // куб конца: низ, верх, ширина
        public float naturalLen;            // длина в метрах с учётом масштаба префаба
    }

    struct Slot
    {
        public PieceInfo info;
        public float len;
    }

    struct Placed
    {
        public PieceInfo info;
        public float s0, s1;
    }

    readonly Dictionary<Mesh, SrcMeshData> _srcCache = new Dictionary<Mesh, SrcMeshData>();
    readonly Dictionary<GameObject, PieceInfo> _infos = new Dictionary<GameObject, PieceInfo>();
    readonly List<Placed> _placed = new List<Placed>();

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

    // ------------------------------------------------------------------ префабы и стыковочные кубы

    static Transform FindDeep(Transform t, string name)
    {
        if (string.IsNullOrEmpty(name))
            return null;
        foreach (Transform c in t)
        {
            if (c.name == name)
                return c;
            Transform r = FindDeep(c, name);
            if (r != null)
                return r;
        }
        return null;
    }

    // Границы куба + высота верхней грани (по нормали вверх) в локальных координатах основного меша.
    // Возвращает bounds и отдельно y верхней плоскости (туда, куда смотрит нормаль +Y куба).
    static void CubeJointData(Transform cube, Matrix4x4 worldToMesh,
                              out Bounds bounds, out float topY, out float botY, out float widthX)
    {
        var cmf = cube.GetComponent<MeshFilter>();
        Bounds lb = (cmf != null && cmf.sharedMesh != null)
            ? cmf.sharedMesh.bounds
            : new Bounds(Vector3.zero, Vector3.one);

        Matrix4x4 m = worldToMesh * cube.localToWorldMatrix;

        // 8 углов куба в пространстве меша
        Vector3 mn = Vector3.positiveInfinity, mx = Vector3.negativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            Vector3 sign = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
            Vector3 p = m.MultiplyPoint3x4(lb.center + Vector3.Scale(lb.extents, sign));
            mn = Vector3.Min(mn, p);
            mx = Vector3.Max(mx, p);
        }
        bounds = new Bounds();
        bounds.SetMinMax(mn, mx);

        // Верхняя и нижняя плоскости — это maxY и minY bounds.
        // Это и есть «верхняя нормаль» и «нижняя нормаль» куба:
        // грань, чья нормаль смотрит вверх/вниз.
        topY = mx.y;
        botY = mn.y;
        widthX = mx.x - mn.x;
    }

    PieceInfo ExtractPiece(GameObject prefab)
    {
        if (prefab == null)
            return null;

        // 1. Собираем ВСЕ MeshFilter в префабе (включая вложенные на любую глубину)
        var allFilters = prefab.GetComponentsInChildren<MeshFilter>(true);
        if (allFilters == null || allFilters.Length == 0)
        {
            Debug.LogWarning($"RoadBuilder: в префабе «{prefab.name}» нет ни одного MeshFilter.", this);
            return null;
        }

        Transform joints = FindDeep(prefab.transform, jointsChildName);

        // 2. Главный меш = самый крупный MeshFilter, который НЕ лежит внутри Joints.
        //    Если Joints нет или все меши внутри — берём просто самый крупный.
        MeshFilter mf = null;
        float bestVol = -1f;
        foreach (var f in allFilters)
        {
            if (f == null || f.sharedMesh == null)
                continue;
            bool underJoints = joints != null && (f.transform == joints || f.transform.IsChildOf(joints));
            if (underJoints)
                continue;

            Bounds b = f.sharedMesh.bounds;
            // Учитываем lossyScale, чтобы сравнивать реальный размер
            Vector3 s = f.transform.lossyScale;
            float vol = Mathf.Abs(b.size.x * s.x) * Mathf.Abs(b.size.y * s.y) * Mathf.Abs(b.size.z * s.z);
            if (vol > bestVol)
            {
                bestVol = vol;
                mf = f;
            }
        }

        // Fallback: если все меши оказались под Joints (или Joints нет, но фильтр пустой) — самый крупный любой
        if (mf == null)
        {
            bestVol = -1f;
            foreach (var f in allFilters)
            {
                if (f == null || f.sharedMesh == null)
                    continue;
                Bounds b = f.sharedMesh.bounds;
                Vector3 s = f.transform.lossyScale;
                float vol = Mathf.Abs(b.size.x * s.x) * Mathf.Abs(b.size.y * s.y) * Mathf.Abs(b.size.z * s.z);
                if (vol > bestVol)
                {
                    bestVol = vol;
                    mf = f;
                }
            }
        }

        if (mf == null || mf.sharedMesh == null)
        {
            Debug.LogWarning($"RoadBuilder: в префабе «{prefab.name}» не удалось выбрать основной меш.", this);
            return null;
        }

        Mesh mesh = mf.sharedMesh;
        Bounds mb = mesh.bounds;
        var info = new PieceInfo { mesh = mesh };
        var mr = mf.GetComponent<MeshRenderer>();
        if (mr != null)
            info.mats = mr.sharedMaterials;

        // Данные стыков по умолчанию — bounds основного меша
        float sBot = mb.min.y, sTop = mb.max.y, sW = mb.size.x;
        float eBot = mb.min.y, eTop = mb.max.y, eW = mb.size.x;
        float z0 = mb.min.z, z1 = mb.max.z;

        Matrix4x4 toMesh = mf.transform.worldToLocalMatrix;
        var cubeList = new List<(Bounds b, float top, float bot, float w, float z)>();

        // 3. Кубы стыков
        if (joints != null)
        {
            // Сначала всё, что имеет MeshFilter / Collider под Joints
            foreach (Transform c in joints.GetComponentsInChildren<Transform>(true))
            {
                if (c == joints) continue;
                bool isCube = c.GetComponent<MeshFilter>() != null
                           || c.GetComponent<BoxCollider>() != null
                           || c.GetComponent<MeshCollider>() != null;
                if (!isCube) continue;

                CubeJointData(c, toMesh, out Bounds cb, out float topY, out float botY, out float wX);
                cubeList.Add((cb, topY, botY, wX, cb.center.z));
            }

            // Если не нашли — любые прямые дети Joints
            if (cubeList.Count < 2)
            {
                cubeList.Clear();
                foreach (Transform c in joints)
                {
                    CubeJointData(c, toMesh, out Bounds cb, out float topY, out float botY, out float wX);
                    cubeList.Add((cb, topY, botY, wX, cb.center.z));
                }
            }
        }

        // 4. Если Joints не дал 2 куба — пробуем взять два самых маленьких меша по краям (по Z)
        if (cubeList.Count < 2)
        {
            cubeList.Clear();
            var smalls = new List<(MeshFilter f, float vol, float z)>();
            foreach (var f in allFilters)
            {
                if (f == null || f.sharedMesh == null || f == mf)
                    continue;
                Bounds b = f.sharedMesh.bounds;
                Vector3 s = f.transform.lossyScale;
                float vol = Mathf.Abs(b.size.x * s.x) * Mathf.Abs(b.size.y * s.y) * Mathf.Abs(b.size.z * s.z);
                // Переводим центр в пространство основного меша
                Vector3 centerInMain = toMesh.MultiplyPoint3x4(f.transform.TransformPoint(b.center));
                smalls.Add((f, vol, centerInMain.z));
            }
            // Берём два с наименьшим объёмом
            smalls.Sort((a, b) => a.vol.CompareTo(b.vol));
            int take = Mathf.Min(2, smalls.Count);
            for (int i = 0; i < take; i++)
            {
                CubeJointData(smalls[i].f.transform, toMesh, out Bounds cb, out float topY, out float botY, out float wX);
                cubeList.Add((cb, topY, botY, wX, cb.center.z));
            }
        }

        if (cubeList.Count >= 2)
        {
            // Сортируем по Z: первый = стартовый куб, последний = конечный
            cubeList.Sort((x, y) => x.z.CompareTo(y.z));
            var start = cubeList[0];
            var end = cubeList[cubeList.Count - 1];

            z0 = start.b.min.z;
            z1 = end.b.max.z;

            // Верхние плоскости (нормаль вверх) — по ним стыкуются соседние кусочки
            sTop = start.top;
            sBot = start.bot;
            sW = start.w;
            eTop = end.top;
            eBot = end.bot;
            eW = end.w;

            info.hasJoints = true;
        }
        else
        {
            Debug.LogWarning($"RoadBuilder: в префабе «{prefab.name}» не найдены 2 стыковочных куба " +
                             $"(Joints=«{jointsChildName}»). Стык по границам основного меша.", this);
        }

        info.zStart = z0;
        info.zEnd = z1;
        if (info.zEnd - info.zStart < 1e-3f)
        {
            info.zStart = mb.min.z;
            info.zEnd = mb.max.z;
        }

        info.sBot = sBot; info.sTop = sTop; info.sW = sW;
        info.eBot = eBot; info.eTop = eTop; info.eW = eW;
        info.naturalLen = (info.zEnd - info.zStart) * Mathf.Abs(mf.transform.lossyScale.z);
        return info;
    }

    bool TryInfo(GameObject prefab, out PieceInfo info)
    {
        info = null;
        if (prefab == null)
            return false;
        if (!_infos.TryGetValue(prefab, out info))
        {
            info = ExtractPiece(prefab);
            _infos[prefab] = info;
        }
        return info != null;
    }

    float AutoJointHeight()
    {
        foreach (var reg in regions)
        {
            if (reg == null)
                continue;
            foreach (var p in reg.pieces)
                if (p != null && TryInfo(p.prefab, out PieceInfo pi) && pi.hasJoints && pi.sTop - pi.sBot > 1e-3f)
                    return pi.sTop - pi.sBot;
        }
        if (TryInfo(defaultPrefab, out PieceInfo di) && di.hasJoints && di.sTop - di.sBot > 1e-3f)
            return di.sTop - di.sBot;
        return 0.3f;
    }

    // ------------------------------------------------------------------ раскладка региона

    // Заполняет _placed кусочками региона [r0, r1].
    // Логика:
    //  1. Вся длина региона ВСЕГДА заполняется defaultPrefab (плиткой).
    //  2. Специальные кусочки (не filler) вставляются поверх: Count = сколько экземпляров.
    //     Count=1 → один одинокий кусок, Count=2 → два и т.д.
    //  3. consecutive=true → специальные идут пачкой друг за другом;
    //     consecutive=false → каждый экземпляр разбрасывается случайно по региону.
    //  4. Filler в списке теперь почти не нужен — default всегда база.
    bool PlanRegion(RoadRegion reg, int regIdx, float r0, float r1)
    {
        _placed.Clear();
        float regLen = r1 - r0;
        if (regLen < 0.1f)
            return false;

        var rng = new System.Random(unchecked(seed * 31 + regIdx * 7919));

        // --- 1. Собираем специальные кусочки (не filler)
        var specials = new List<Slot>();
        if (reg != null)
        {
            foreach (RoadPiece p in reg.pieces)
            {
                if (p == null || p.filler || !TryInfo(p.prefab, out PieceInfo info))
                    continue;
                float len = p.length > 0.05f ? p.length : info.naturalLen;
                if (len < 0.05f)
                    continue;
                for (int k = 0; k < p.count; k++)
                    specials.Add(new Slot { info = info, len = len });
            }
        }

        // --- 2. Базовый default (всегда заполняет всё)
        PieceInfo defInfo = null;
        float defLen = 0f;
        if (TryInfo(defaultPrefab, out defInfo))
        {
            // defaultLength > 0 перекрывает длину из стыков, как Length у кусочков в списке
            defLen = defaultLength > 0.05f ? defaultLength : defInfo.naturalLen;
        }

        // Если нет ни default, ни specials — регион будет простым асфальтом
        if (defInfo == null && specials.Count == 0)
            return false;

        // --- 3. Размещаем специальные
        // Список занятых интервалов [start, end] внутри региона (относительно 0..regLen)
        var occupied = new List<Vector2>(); // x=localStart, y=localEnd

        bool consecutive = reg != null && reg.consecutive;

        if (specials.Count > 0)
        {
            if (consecutive)
            {
                // Пачка друг за другом. Случайная позиция пачки внутри региона.
                float packLen = 0f;
                foreach (var sl in specials) packLen += sl.len;
                packLen = Mathf.Min(packLen, regLen * 0.98f);

                float packStart = 0f;
                if (packLen < regLen - 0.1f)
                    packStart = (float)(rng.NextDouble() * (regLen - packLen));

                float cur = packStart;
                float scale = packLen / Mathf.Max(1e-4f, specials.Sum(s => s.len));
                foreach (var sl in specials)
                {
                    float L = sl.len * scale;
                    float a = cur;
                    float b = cur + L;
                    occupied.Add(new Vector2(a, b));
                    _placed.Add(new Placed { info = sl.info, s0 = r0 + a, s1 = r0 + b });
                    cur = b;
                }
            }
            else
            {
                // Разброс: каждый экземпляр независимо, стараемся не пересекаться
                // Сначала перемешаем порядок
                for (int i = specials.Count - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    var tmp = specials[i];
                    specials[i] = specials[j];
                    specials[j] = tmp;
                }

                foreach (var sl in specials)
                {
                    float L = Mathf.Min(sl.len, regLen * 0.9f);
                    // Пробуем найти свободное место (несколько попыток)
                    bool placed = false;
                    for (int attempt = 0; attempt < 40; attempt++)
                    {
                        float a = (float)(rng.NextDouble() * (regLen - L));
                        float b = a + L;
                        bool overlap = false;
                        foreach (var o in occupied)
                        {
                            if (a < o.y && b > o.x) { overlap = true; break; }
                        }
                        if (!overlap)
                        {
                            occupied.Add(new Vector2(a, b));
                            _placed.Add(new Placed { info = sl.info, s0 = r0 + a, s1 = r0 + b });
                            placed = true;
                            break;
                        }
                    }
                    // Если не нашли — всё равно ставим в случайное место (перекроет)
                    if (!placed)
                    {
                        float a = (float)(rng.NextDouble() * (regLen - L));
                        occupied.Add(new Vector2(a, a + L));
                        _placed.Add(new Placed { info = sl.info, s0 = r0 + a, s1 = r0 + a + L });
                    }
                }
            }
        }

        // --- 4. Заполняем ВСЕ оставшиеся дыры default-кусочками
        if (defInfo != null && defLen > 0.05f)
        {
            // Сортируем занятые интервалы
            occupied.Sort((a, b) => a.x.CompareTo(b.x));

            float cursor = 0f;
            for (int i = 0; i <= occupied.Count; i++)
            {
                float gapStart = cursor;
                float gapEnd = (i < occupied.Count) ? occupied[i].x : regLen;

                if (gapEnd - gapStart > 0.05f)
                {
                    // Нарезаем default-плитки в этот gap
                    float pos = gapStart;
                    while (pos < gapEnd - 0.01f)
                    {
                        float remain = gapEnd - pos;
                        float L = Mathf.Min(defLen, remain);
                        // последний кусок в gap растягиваем до конца, чтобы не было дыр
                        if (remain < defLen * 1.5f)
                            L = remain;

                        _placed.Add(new Placed
                        {
                            info = defInfo,
                            s0 = r0 + pos,
                            s1 = r0 + pos + L
                        });
                        pos += L;
                    }
                }

                if (i < occupied.Count)
                    cursor = occupied[i].y;
            }
        }

        // Сортируем все placed по s0 (чтобы идти по порядку)
        _placed.Sort((a, b) => a.s0.CompareTo(b.s0));

        return _placed.Count > 0;
    }

    int IndexAtS(float s, bool ceil)
    {
        int lo = 0, hi = _m - 1;
        if (s <= _s[0]) return 0;
        if (s >= _s[hi]) return hi;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) >> 1;
            if (_s[mid] <= s) lo = mid;
            else hi = mid;
        }
        if (!ceil) return lo;
        return _s[lo] >= s - 1e-4f ? lo : hi;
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

        for (int i = 0; i < M; i++)
        {
            float phi = bank[i] * Mathf.Deg2Rad;
            Vector3 upB = _up[i] * Mathf.Cos(phi) + _rightH[i] * Mathf.Sin(phi);
            Vector3 rB = Vector3.Cross(upB, _fwd[i]).normalized;
            _right[i] = rB;
            _up[i] = Vector3.Cross(_fwd[i], rB).normalized;
            _edgeL[i] = _pos[i] - rB * (roadWidth * 0.5f);
            _edgeR[i] = _pos[i] + rB * (roadWidth * 0.5f);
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
        _customNormalRanges.Clear();
        _infos.Clear();

        List<int> triRoadDefault = TriList(roadMaterial);
        List<int> triConc = TriList(concreteMaterial);
        List<int> triSlope = TriList(slopeMaterial);

        // Единый масштаб высоты для всех кусочков.
        // jointHeight = 0 → не трогаем высоту (sy = 1).
        // Иначе sy = jointHeight / высота_стыка_из_первого_префаба.
        // Масштаб применяется ОТ верхней грани куба вниз — стык не едет.
        float globalSy = 1f;
        if (jointHeight > 0.001f)
        {
            float refH = AutoJointHeight();
            if (refH > 0.001f)
                globalSy = jointHeight / refH;
        }

        // ---- регионы
        int regN = Mathf.Max(1, regions.Count);
        _regionS = new float[regN + 1];
        for (int r = 0; r <= regN; r++)
            _regionS[r] = _total * r / regN;

        for (int r = 0; r < regN; r++)
        {
            float r0 = _regionS[r], r1 = _regionS[r + 1];
            RoadRegion reg = r < regions.Count ? regions[r] : null;

            if (PlanRegion(reg, r, r0, r1))
            {
                for (int k = 0; k < _placed.Count; k++)
                {
                    Placed pl = _placed[k];
                    bool atRoadStart = !closed && pl.s0 <= 1e-3f;
                    bool atRoadEnd = !closed && pl.s1 >= _total - 1e-3f;
                    float p0 = pl.s0 - (atRoadStart ? 0f : seamOverlap * 0.5f);
                    float p1 = pl.s1 + (atRoadEnd ? 0f : seamOverlap * 0.5f);
                    BendPiece(pl.info, p0, p1, globalSy);
                }
            }
            else
            {
                // простой асфальт на весь регион
                int a = IndexAtS(r0, false);
                int b = IndexAtS(r1, true);
                if (b <= a)
                    continue;
                float segLen = Mathf.Max(0.01f, _s[b] - _s[a]);
                float vTile = closed ? Mathf.Max(1f, Mathf.Round(segLen / roadTileLength)) : segLen / roadTileLength;
                float vScale = vTile / segLen;
                float jt = jointTop;
                Sweep(a, b, triRoadDefault, i =>
                {
                    Vector3 mid = _pos[i] + _up[i] * jt;
                    Vector3 half = _right[i] * (roadWidth * 0.5f);
                    return new[] { mid - half, mid + half };
                }, 1f / Mathf.Max(1f, roadWidth), vScale);
            }
        }

        float slopeUv = 1f / slopeTile;
        float concUv = 1f / concreteTile;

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

        // нормали: насыпь/мосты/асфальт пересчитываются, у кусочков — свои из префаба
        _mesh.RecalculateNormals();
        if (_customNormalRanges.Count > 0 && _n.Count == _v.Count)
        {
            Vector3[] nrm = _mesh.normals;
            foreach (Vector2Int rg in _customNormalRanges)
                for (int i = rg.x; i < rg.x + rg.y; i++)
                    nrm[i] = transform.InverseTransformDirection(_n[i]).normalized;
            _mesh.normals = nrm;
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

    // Изгибает один кусочек по сплайну на отрезке [p0, p1].
    // Стыковка как пазл + единый масштаб высоты:
    //  - верхние грани стыковочных кубов соседних кусочков
    //    всегда на jointTop → стык не ломается;
    //  - globalSy одинаковый для всех кусочков;
    //  - масштаб применяется ОТ верхней грани куба вниз
    //    (верх стоит на месте, «тело» сжимается/растягивается);
    //  - jointHeight = 0 → globalSy = 1 (высота как в префабе).
    void BendPiece(PieceInfo pi, float p0, float p1, float globalSy)
    {
        SrcMeshData src = GetSrcMesh(pi.mesh, Mathf.Max(2, bendSegments));

        var smTargets = new List<int>[src.tris.Length];
        for (int sm = 0; sm < src.tris.Length; sm++)
        {
            Material mat = (pi.mats != null && sm < pi.mats.Length && pi.mats[sm] != null)
                ? pi.mats[sm]
                : roadMaterial;
            smTargets[sm] = TriList(mat);
        }

        float lenZ = Mathf.Max(1e-4f, pi.zEnd - pi.zStart);
        float sz = Mathf.Max(1e-4f, (p1 - p0) / lenZ);
        float sy = Mathf.Max(1e-4f, globalSy);
        int baseV = _v.Count;

        for (int j = 0; j < src.v.Length; j++)
        {
            Vector3 v = src.v[j];
            float t = (v.z - pi.zStart) / lenZ;
            float tc = Mathf.Clamp01(t);
            float dist = p0 + t * (p1 - p0);

            // Верх стыка в начале и в конце куска (плоскость с нормалью вверх)
            float top = Mathf.Lerp(pi.sTop, pi.eTop, tc);

            // 1) сдвигаем так, чтобы верх куба = jointTop
            // 2) масштабируем относительно этого верха (стык не едет)
            float y = jointTop + (v.y - top) * sy;

            float w = Mathf.Lerp(pi.sW, pi.eW, tc);
            float sx = roadWidth / Mathf.Max(1e-4f, w);

            SampleAtS(dist, 0, _m - 1, out Vector3 pos, out Vector3 right, out Vector3 up, out Vector3 fwd);

            _v.Add(pos + right * (v.x * sx) + up * y);

            Vector3 sn = src.n[j];
            _n.Add((right * (sn.x / sx) + up * (sn.y / sy) + fwd * (sn.z / sz)).normalized);

            _uv.Add(src.uv != null && j < src.uv.Length ? src.uv[j] : Vector2.zero);
        }
        _customNormalRanges.Add(new Vector2Int(baseV, src.v.Length));

        for (int sm = 0; sm < src.tris.Length; sm++)
        {
            int[] t = src.tris[sm];
            List<int> dst = smTargets[sm];
            for (int k = 0; k < t.Length; k++)
                dst.Add(baseV + t[k]);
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

    [ContextMenu("New Random Seed")]
    public void NewRandomSeed()
    {
#if UNITY_EDITOR
        Undo.RecordObject(this, "New Road Seed");
#endif
        seed = Random.Range(0, 1000000);
#if UNITY_EDITOR
        EditorUtility.SetDirty(this);
#endif
        RequestRebuild();
    }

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

        public override void OnInspectorGUI()
        {
            var rb = (RoadBuilder)target;

            EditorGUILayout.HelpBox(
                $"Регионов: {Mathf.Max(1, rb.regions.Count)}. Сид: {rb.seed}",
                MessageType.Info);

            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button("Новый случайный сид"))
                rb.NewRandomSeed();

            if (GUILayout.Button("Пересобрать"))
                rb.Rebuild();

            EditorGUILayout.EndHorizontal();

            DrawDefaultInspector();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Террейн", EditorStyles.boldLabel);

            if (GUILayout.Button("Прокопать холм под дорогой"))
                rb.CarveTerrain();

            if (GUILayout.Button("Вернуть террейн как был"))
                rb.RestoreTerrain();

            if (GUILayout.Button("Притянуть узлы сплайна к земле"))
                rb.SnapSplineToTerrain();

            EditorGUILayout.Space();

            if (GUILayout.Button("Забыть резервную копию рельефа"))
                rb.ForgetTerrainBackup();

            EditorGUILayout.HelpBox(
                "Первая прокопка сохраняет исходный рельеф. " +
                "Повторная прокопка использует исходную копию.",
                MessageType.Info);
        }


        void OnSceneGUI()
        {
            var rb = (RoadBuilder)target;
            if (rb == null || rb._pos == null || rb._regionS == null || rb._m < 2)
                return;

            Handles.color = new Color(1f, 0.78f, 0.1f, 1f);
            for (int r = 0; r < rb._regionS.Length - 1; r++)
            {
                rb.SampleAtS(rb._regionS[r], 0, rb._m - 1, out Vector3 p, out Vector3 right, out _, out _);
                Vector3 h = right * (rb.roadWidth * 0.6f);
                Handles.DrawLine(p - h, p + h, 3f);
                string nm = r < rb.regions.Count && rb.regions[r] != null ? rb.regions[r].name : "по умолчанию";
                Handles.Label(p + Vector3.up * 2f, $"[{r}] {nm}");
            }
        }
    }
#endif
}