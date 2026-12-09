using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

[Serializable]
public struct CellSpriteWithDirections
{
    public Sprite cellSprite;
    public bool upRoad;
    public bool rightRoad;
    public bool downRoad;
    public bool leftRoad;
}

[Serializable]
public struct AvailableCells
{
    [Tooltip("Ячейка начала пути")]
    public CellSpriteWithDirections startCell;
    [Tooltip("Ячейка конца пути")]
    public CellSpriteWithDirections endCell;
    [Tooltip("Пустая ячейка (без дороги)")]
    public CellSpriteWithDirections emptyCell;
    [Tooltip("Ячейка прямого пути")]
    public CellSpriteWithDirections straightCell;
    [Tooltip("Ячейка поворотного пути")]
    public CellSpriteWithDirections turnCell;
    [Tooltip("Ячейка т-образного перекрестка")]
    public CellSpriteWithDirections tcrossCell;
    [Tooltip("Ячейка x-образного перекрестка")]
    public CellSpriteWithDirections xcrossCell;
}

public class MinigameManager : MonoBehaviour
{
    public static MinigameManager Instance { get; private set; }

    [Header("ПЕРЕМЕННЫЕ:")]
    public int cellsWidth = 5;
    public int cellsHeight = 6;
    [Tooltip("Шанс (1 из N), что ячейка будет пустой и неповоротной")]
    public int emptyChanceOneIn = 4;
    [Tooltip("Пересоздавать поле при запуске игры. Выключено = берём то, что лежит в сцене.")]
    public bool regenerateOnPlay = false;

    [Header("ССЫЛКИ:")]
    public MinigameCell cellPrefab;
    [Tooltip("Объект с GridLayoutGroup, куда кладутся ячейки")]
    public GameObject gridField;

    [Header("ГРАФИКА:")]
    public AvailableCells cellsWithDirections;

    private MinigameCell[,] _cells;
    private GridLayoutGroup _gridLayout;

    // 0-Верх, 1-Право, 2-Низ, 3-Лево. Начало координат в левом верхнем углу.
    private readonly Vector2Int[] directions =
    {
        new Vector2Int(0, -1),
        new Vector2Int(1, 0),
        new Vector2Int(0, 1),
        new Vector2Int(-1, 0)
    };

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        if (regenerateOnPlay || !CollectCells())
            Generate();

        CheckCircuit();
    }

    // ---------- ГЕНЕРАЦИЯ (работает и в редакторе) ----------

    public void Generate()
    {
        if (cellPrefab == null || gridField == null)
        {
            Debug.LogError("MinigameManager: не назначены cellPrefab или gridField", this);
            return;
        }

        ClearField();
        ConfigureGrid();

        _cells = new MinigameCell[cellsWidth, cellsHeight];

        // Порядок спавна: столбцами (x снаружи, y внутри) - совпадает с Start Axis = Vertical
        for (int x = 0; x < cellsWidth; x++)
        {
            for (int y = 0; y < cellsHeight; y++)
            {
                MinigameCell cell = SpawnCell();
                cell.name = $"Cell_{x}_{y}";

                CellType type = PickType(x, y);
                var data = GetSpriteData(type);
                int rot = type == CellType.isRotatable ? UnityEngine.Random.Range(0, 4) : 0;

                cell.Init(x * cellsHeight + y, type, data, rot);
                _cells[x, y] = cell;
            }
        }

        CheckCircuit();

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            EditorUtility.SetDirty(this);
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }
#endif
    }

    private CellType PickType(int x, int y)
    {
        if (x == 0 && y == 0) return CellType.isStart;
        if (x == cellsWidth - 1 && y == cellsHeight - 1) return CellType.isEnd;
        return UnityEngine.Random.Range(0, emptyChanceOneIn) == 0
            ? CellType.isNonRotatable
            : CellType.isRotatable;
    }

    private CellSpriteWithDirections GetSpriteData(CellType type)
    {
        switch (type)
        {
            case CellType.isStart: return cellsWithDirections.startCell;
            case CellType.isEnd: return cellsWithDirections.endCell;
            case CellType.isNonRotatable: return cellsWithDirections.emptyCell;
            default:
                switch (UnityEngine.Random.Range(0, 4))
                {
                    case 1: return cellsWithDirections.turnCell;
                    case 2: return cellsWithDirections.tcrossCell;
                    case 3: return cellsWithDirections.xcrossCell;
                    default: return cellsWithDirections.straightCell;
                }
        }
    }

    private MinigameCell SpawnCell()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(cellPrefab.gameObject, gridField.transform);
            Undo.RegisterCreatedObjectUndo(go, "Generate minigame field");
            return go.GetComponent<MinigameCell>();
        }
#endif
        return Instantiate(cellPrefab, gridField.transform, false);
    }

    private void ClearField()
    {
        Transform root = gridField.transform;
        for (int i = root.childCount - 1; i >= 0; i--)
        {
            GameObject child = root.GetChild(i).gameObject;
            if (Application.isPlaying) Destroy(child);
            else DestroyImmediate(child);
        }
    }

    private void ConfigureGrid()
    {
        _gridLayout = gridField.GetComponent<GridLayoutGroup>();
        if (_gridLayout == null)
        {
            Debug.LogError("На gridField нет GridLayoutGroup", this);
            return;
        }

        _gridLayout.startCorner = GridLayoutGroup.Corner.UpperLeft;
        _gridLayout.startAxis = GridLayoutGroup.Axis.Vertical;
        _gridLayout.constraint = GridLayoutGroup.Constraint.FixedRowCount;
        _gridLayout.constraintCount = cellsHeight;
    }

    // Подхватываем уже лежащие в сцене ячейки. false = их нет или количество не сходится.
    private bool CollectCells()
    {
        if (gridField == null) return false;

        var list = new List<MinigameCell>(gridField.GetComponentsInChildren<MinigameCell>(true));
        if (list.Count != cellsWidth * cellsHeight) return false;

        _cells = new MinigameCell[cellsWidth, cellsHeight];
        for (int x = 0; x < cellsWidth; x++)
            for (int y = 0; y < cellsHeight; y++)
                _cells[x, y] = list[x * cellsHeight + y];

        return true;
    }

    // ---------- ЛОГИКА ----------

    public int GetMinigameCellsCount() => _cells.Length;

    public void CheckCircuit()
    {
        // В редакторе поле может быть ещё не собрано в массив
        if (_cells == null && !CollectCells()) return;

        for (int x = 0; x < cellsWidth; x++)
            for (int y = 0; y < cellsHeight; y++)
                _cells[x, y].SetIfConnected(false);

        // Старт - ячейка (0,0)
        Vector2Int startPos = Vector2Int.zero;
        MinigameCell startCell = _cells[0, 0];

        if (startCell.HasAnyRoad())
        {
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(startPos);
            startCell.SetIfConnected(true);

            while (queue.Count > 0)
            {
                Vector2Int cur = queue.Dequeue();
                MinigameCell curCell = _cells[cur.x, cur.y];

                for (int i = 0; i < 4; i++)
                {
                    Vector2Int np = cur + directions[i];
                    if (np.x < 0 || np.x >= cellsWidth || np.y < 0 || np.y >= cellsHeight) continue;

                    MinigameCell nb = _cells[np.x, np.y];
                    if (nb.GetIfConnected() || !nb.HasAnyRoad()) continue;

                    if (GetRoad(curCell, i) && GetRoad(nb, GetOppositeDirection(i)))
                    {
                        nb.SetIfConnected(true);
                        queue.Enqueue(np);
                    }
                }
            }
        }

        UpdateVisuals();
    }

    private bool GetRoad(MinigameCell cell, int direction)
    {
        switch (direction)
        {
            case 0: return cell.cellSpriteWithDirections.upRoad;
            case 1: return cell.cellSpriteWithDirections.rightRoad;
            case 2: return cell.cellSpriteWithDirections.downRoad;
            case 3: return cell.cellSpriteWithDirections.leftRoad;
        }
        return false;
    }

    private int GetOppositeDirection(int direction) => (direction + 2) % 4;

    private void UpdateVisuals()
    {
        for (int x = 0; x < cellsWidth; x++)
            for (int y = 0; y < cellsHeight; y++)
                _cells[x, y].SetCellColor(_cells[x, y].GetIfConnected() ? Color.cyan : Color.white);
    }
}