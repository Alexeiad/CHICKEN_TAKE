using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;


#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

public class MinigameManager : MonoBehaviour
{
    public static MinigameManager Instance { get; private set; }

    [Header("УРОВЕНЬ:")]
    public MinigameLevelLoader levelLoader;
    public MinigameLevelDataSO currentLevel;

    [Header("ПЕРЕМЕННЫЕ:")]
    public int cellsWidth = 2;
    public int cellsHeight = 2;

    [Tooltip("Шанс (1 из N), что ячейка будет пустой и неповоротной")]
    public int emptyChanceOneIn = 4;

    [Header("ССЫЛКИ:")]
    public MinigameCell cellPrefab;

    [Tooltip("Объект с GridLayoutGroup, куда кладутся ячейки")]
    public GameObject gridField;

    [Header("ГРАФИКА:")]
    public List<MinigameCellData> cellsData = new List<MinigameCellData>();

    public GameObject winPanel;

    public CellSpriteWithDirections currentSpriteWithDirection;

    // Сохранённые параметры поля, которое сейчас отображается в сцене.
    // Они нужны, чтобы при запуске игры не загружать другой уровень.
    [SerializeField, HideInInspector]
    private int _activeWidth;

    [SerializeField, HideInInspector]
    private int _activeHeight;

    [SerializeField, HideInInspector]
    private Vector2Int _startPosition;

    [SerializeField, HideInInspector]
    private bool _previewConfigured;

    // Первый индекс — X, второй — Y.
    private MinigameCell[,] _cells;

    private GridLayoutGroup _gridLayout;

    private bool _isCompleted;


    // ИНИЦИАЛИЗАЦИЯ

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        // Ничего не загружаем и не генерируем!
        // Используем параметры поля, сохранённые кнопкой
        // "Обновить отображение поля"

        if (!_previewConfigured)
        {
            // Начальные значения для старых сцен,
            // в которых ещё не нажимали новую кнопку
            _activeWidth = cellsWidth;
            _activeHeight = cellsHeight;
            _startPosition = Vector2Int.zero;
        }

        InitializeGameLogic();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void Execute()
    {
        Generate();
    }

    public void Execute(MinigameLevelDataSO currentLevel)
    {
        Generate();
    }


    private void InitializeGameLogic()
    {
        if (!CollectCells())
        {
            Debug.LogError(
                "MinigameManager: Не удалось собрать игровое поле! " +
                "Проверь размеры и нажми «Обновить отображение поля» в редакторе.",
                this
            );

            return;
        }

        CheckCircuit();
    }


    // ОБНОВЛЕНИЕ ОТОБРАЖЕНИЯ ПОЛЯ
    public void ShowFieldFromCurrentData()
    {
        SetNewLevel();

        if (currentLevel != null)
        {
            ShowCustomLevel();
        }
        else
        {
            Generate();
        }

        CheckCircuit();
    }

    private void ShowCustomLevel()
    {
        if (levelLoader == null)
        {
            Debug.LogError(
                "MinigameManager: Не назначен LevelLoader!",
                this
            );

            return;
        }

        if (gridField == null)
        {
            Debug.LogError(
                "MinigameManager: Не назначен gridField!",
                this
            );

            return;
        }

        if (currentLevel.gridSizeX <= 0 ||
            currentLevel.gridSizeY <= 0)
        {
            Debug.LogError(
                "MinigameManager: Размеры пользовательского уровня должны быть больше нуля!",
                this
            );

            return;
        }

        _activeWidth = currentLevel.gridSizeX;
        _activeHeight = currentLevel.gridSizeY;
        _startPosition = currentLevel.startPosition;

        levelLoader.LoadLevel(currentLevel);

        if (!CollectCells())
        {
            Debug.LogError(
                "MinigameManager: Не удалось собрать клетки загруженного уровня. " +
                "Проверь настройки LevelLoader и gridField.",
                this
            );

            return;
        }

        _previewConfigured = true;

        CheckCircuit();
        MarkSceneDirty();
    }


    // СЛУЧАЙНАЯ ГЕНЕРАЦИЯ
    public void Generate()
    {
        if (gridField == null || cellPrefab == null)
        {
            Debug.LogError(
                "MinigameManager: Не назначены cellPrefab или gridField!",
                this
            );

            return;
        }

        if (cellsWidth <= 0 || cellsHeight <= 0)
        {
            Debug.LogError(
                "MinigameManager: Размеры поля должны быть больше нуля!",
                this
            );

            return;
        }

        if (!ValidateCellData())
            return;

        _activeWidth = cellsWidth;
        _activeHeight = cellsHeight;
        _startPosition = Vector2Int.zero;

        if (!ConfigureGrid(_activeWidth))
            return;

        ClearField();

        _cells = new MinigameCell[_activeWidth, _activeHeight];

        // Слева направо, сверху вниз.
        for (int y = 0; y < _activeHeight; y++)
        {
            for (int x = 0; x < _activeWidth; x++)
            {
                MinigameCell cell = SpawnCell();

                if (cell == null)
                {
                    Debug.LogError(
                        $"MinigameManager: Не удалось создать клетку ({x}, {y})!",
                        this
                    );

                    return;
                }

                cell.name = $"Cell_{x}_{y}";

                CellType type = PickType(x, y);
                CellSpriteWithDirections data = GetSpriteData(type);

                int rotation = type == CellType.isRotatable
                    ? Random.Range(0, 4)
                    : 0;

                int index = y * _activeWidth + x;

                cell.Init(index, type, data, rotation);

                _cells[x, y] = cell;
            }
        }

        _previewConfigured = true;

        CheckCircuit();
        MarkSceneDirty();
    }

    private bool ValidateCellData()
    {
        if (cellsData == null || cellsData.Count < 7)
        {
            Debug.LogError(
                "MinigameManager: Для генерации необходимо минимум " +
                "7 шаблонов клеток в списке cellsData!",
                this
            );

            return false;
        }

        for (int i = 0; i < 7; i++)
        {
            if (cellsData[i] == null)
            {
                Debug.LogError(
                    $"MinigameManager: Шаблон cellsData[{i}] не назначен!",
                    this
                );

                return false;
            }
        }

        return true;
    }

    private CellType PickType(int x, int y)
    {
        if (x == 0 && y == 0)
            return CellType.isStart;

        if (x == _activeWidth - 1 &&
            y == _activeHeight - 1)
            return CellType.isEnd;

        int emptyChance = Mathf.Max(1, emptyChanceOneIn);

        return Random.Range(0, emptyChance) == 0
            ? CellType.isNonRotatable
            : CellType.isRotatable;
    }

    private CellSpriteWithDirections GetSpriteData(CellType type)
    {
        switch (type)
        {
            case CellType.isStart:
                return cellsData[0].cell;

            case CellType.isEnd:
                return cellsData[1].cell;

            case CellType.isNonRotatable:
                return cellsData[2].cell;

            default:
                switch (Random.Range(0, 4))
                {
                    case 1:
                        return cellsData[3].cell;

                    case 2:
                        return cellsData[4].cell;

                    case 3:
                        return cellsData[5].cell;

                    default:
                        return cellsData[6].cell;
                }
        }
    }


    // СОЗДАНИЕ И УДАЛЕНИЕ КЛЕТОК

    private MinigameCell SpawnCell()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(
                cellPrefab.gameObject,
                gridField.transform
            );

            if (go == null)
                return null;

            Undo.RegisterCreatedObjectUndo(
                go,
                "Generate minigame field"
            );

            return go.GetComponent<MinigameCell>();
        }
#endif

        return Instantiate(
            cellPrefab,
            gridField.transform,
            false
        );
    }

    private void ClearField()
    {
        if (gridField == null)
            return;

        Transform root = gridField.transform;

        for (int i = root.childCount - 1; i >= 0; i--)
        {
            GameObject child = root.GetChild(i).gameObject;

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                Undo.DestroyObjectImmediate(child);
                continue;
            }
#endif

            Destroy(child);
        }

        _cells = null;
    }


    // НАСТРОЙКА СЕТКИ (ДОПИСАТЬ ДЛЯ ОТОБРАЖЕНИЯ
    // В ЦЕНТРЕ ЭКРАНА С ВЫЧИСЛЯЕМЫМИ РАЗМЕРАМИ ЯЧЕЙКИ!!!)
    private bool ConfigureGrid(int width)
    {
        if (gridField == null)
            return false;

        _gridLayout = gridField.GetComponent<GridLayoutGroup>();

        if (_gridLayout == null)
        {
            Debug.LogError(
                "MinigameManager: На gridField отсутствует GridLayoutGroup!",
                this
            );

            return false;
        }

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.Undo.RecordObject(_gridLayout, "Configure Minigame Grid");
        }
#endif

        _gridLayout.startCorner =
            GridLayoutGroup.Corner.UpperLeft;

        _gridLayout.startAxis =
            GridLayoutGroup.Axis.Horizontal;

        _gridLayout.constraint =
            GridLayoutGroup.Constraint.FixedColumnCount;

        _gridLayout.constraintCount = width;

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.EditorUtility.SetDirty(_gridLayout);
        }
#endif

        return true;
    }



    // СБОР УЖЕ СОЗДАННЫХ КЛЕТОК
    private bool CollectCells()
    {
        if (gridField == null)
            return false;

        if (_activeWidth <= 0 || _activeHeight <= 0)
            return false;

        if (!ConfigureGrid(_activeWidth))
            return false;

        List<MinigameCell> list =
            new List<MinigameCell>(
                gridField.GetComponentsInChildren<MinigameCell>(true)
            );

        int expectedCount = _activeWidth * _activeHeight;

        if (list.Count != expectedCount)
        {
            Debug.LogError(
                $"MinigameManager: Неверное количество клеток! " +
                $"Ожидалось: {expectedCount}, получено: {list.Count}.",
                this
            );

            _cells = null;
            return false;
        }

        _cells = new MinigameCell[_activeWidth, _activeHeight];

        for (int y = 0; y < _activeHeight; y++)
        {
            for (int x = 0; x < _activeWidth; x++)
            {
                int index = y * _activeWidth + x;
                MinigameCell cell = list[index];

                if (cell == null)
                {
                    Debug.LogError(
                        $"MinigameManager: Клетка с индексом {index} отсутствует!",
                        this
                    );

                    _cells = null;
                    return false;
                }

                _cells[x, y] = cell;
            }
        }

        return true;
    }


    // ЛОГИКА ПОДСВЕТКИ
    public int GetMinigameCellsCount()
    {
        return _cells == null ? 0 : _cells.Length;
    }

    public void CheckCircuit()
    {
        if (_cells == null && !CollectCells())
            return;

        if (_cells.GetLength(0) != _activeWidth ||
            _cells.GetLength(1) != _activeHeight)
        {
            if (!CollectCells())
                return;
        }

        var roads = new (
            bool up,
            bool right,
            bool down,
            bool left
        )[_activeWidth, _activeHeight];

        for (int x = 0; x < _activeWidth; x++)
        {
            for (int y = 0; y < _activeHeight; y++)
            {
                CellSpriteWithDirections data =
                    _cells[x, y].cellSpriteWithDirections;

                roads[x, y] = (
                    data.upRoad,
                    data.rightRoad,
                    data.downRoad,
                    data.leftRoad
                );
            }
        }

        bool[,] connected = GridLogic.GetConnectedCells(
            roads,
            _startPosition
        );

        for (int x = 0; x < _activeWidth; x++)
        {
            for (int y = 0; y < _activeHeight; y++)
            {
                _cells[x, y].SetIfConnected(connected[x, y]);
            }
        }

        CheckWinCondition(connected);

        UpdateVisuals();
    }


    // ПРОВЕРКА УСЛОВИЯ ПОБЕДЫ
    private void CheckWinCondition(bool[,] connected)
    {
        if (_isCompleted)
            return;

        Vector2Int end = currentLevel.endPosition;

        Debug.Log($"ENDPOS: {end}");

        if (connected[end.x, end.y])
        {
            _isCompleted = true;

            SetWinPanelActive(true);

            Debug.Log("ДОРОГА СОБРАНА! Мини-игра завершена!");
        }

        SetCellsInteractable(!_isCompleted);
    }


    private void SetCellsInteractable(bool isInteractable)
    {
        for (int x = 0; x < _activeWidth; x++)
        {
            for (int y = 0; y < _activeHeight; y++)
            {
                Button cellButton = _cells[x, y].gameObject.GetComponent<Button>();
                if (cellButton != null) cellButton.interactable = isInteractable;
            }
        }
    }

    private void SetWinPanelActive(bool isActive)
    {
        winPanel.SetActive(isActive);
    }


    private void SetNewLevel()
    {
        _isCompleted = false;
        SetWinPanelActive(false);
        //SetCellsInteractable(true);
    }



    // ВИЗУАЛЬНОЕ ОБНОВЛЕНИЕ
    private void UpdateVisuals()
    {
        if (_cells == null)
            return;

        for (int x = 0; x < _activeWidth; x++)
        {
            for (int y = 0; y < _activeHeight; y++)
            {
                Color color = _cells[x, y].GetIfConnected()
                    ? Color.cyan
                    : Color.white;

                _cells[x, y].SetCellColor(color);
            }
        }
    }


    // СОХРАНЕНИЕ ИЗМЕНЕНИЙ СЦЕНЫ В РЕДАКТОРЕ
    private void MarkSceneDirty()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            EditorUtility.SetDirty(this);
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }
#endif
    }

}
