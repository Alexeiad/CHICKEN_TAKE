using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditorInternal.Profiling.Memory.Experimental;
using UnityEngine;
using UnityEngine.UI;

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
    [Tooltip("Количество ячеек на игровом поле в ширину")]
    public int cellsWidth = 5;
    [Tooltip("Количество ячеек на игровом поле в высоту")]
    public int cellsHeight = 6;

    [Header("ССЫЛКИ:")]
    [Tooltip("Ссылка на префаб игровой ячейки")]
    public MinigameCell cellPrefab;

    [Tooltip("Ссылка на родительский GridLayoutGroup, куда будут спавниться ячейки")]
    public GameObject gridField;

    [Header("ГРАФИКА:")]
    [Tooltip("Спрайты ячеек с назначенными направлениями")]
    public AvailableCells cellsWithDirections;

    private MinigameCell[,] _minigameCells;

    private GridLayoutGroup _gridLayout;

    // Направления: 0-Верх, 1-Право, 2-Низ, 3-Лево
    // ОТНОСИТЕЛЬНО НАЧАЛА КООРДИНАТ В ЛЕВОМ ВЕРХНЕМ УГЛУ!!!
    private Vector2Int[] directions = {
        new Vector2Int(0, -1),  // Up
        new Vector2Int(1, 0),  // Right
        new Vector2Int(0, 1), // Down
        new Vector2Int(-1, 0)  // Left
    };

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        _minigameCells = new MinigameCell[cellsWidth, cellsHeight];

        if (gridField.TryGetComponent<GridLayoutGroup>(out _gridLayout))
        {
            SpawnCells();
        }
    }

    private void SpawnCells()
    {
        int cellsCount = cellsWidth * cellsHeight;

        _gridLayout.constraintCount = cellsHeight;

        if (cellPrefab != null)
        {
            for (int x = 0; x < cellsWidth; x++)
            {
                for (int y = 0; y < cellsHeight; y++)
                {
                    MinigameCell spawnedCell = Instantiate(cellPrefab, gridField.transform, false);
                    
                    if (x == cellsWidth - 1 && y == cellsHeight - 1)
                    {
                        spawnedCell.SetLastCell();
                    }

                    spawnedCell.SetRandomCellSpriteWithDirections();

                    _minigameCells[x, y] = spawnedCell;

                    Debug.Log($"Создана ячейка поля с индексом: {spawnedCell.Index} и x={x}, y={y}");
                }
            }
        }

        CheckCircuit();
    }

    public int GetMinigameCellsCount()
    {
        return _minigameCells.Length;
    }

    public void CheckCircuit()
    {
        // Сбрасываем всё поле
        for (int x = 0; x < cellsWidth; x++)
            for (int y = 0; y < cellsHeight; y++)
                _minigameCells[x, y].SetIfConnected(false);


        // Находим первую попавшуюся ячейку с проводом для старта
        MinigameCell startCell = null;
        Vector2Int startPos = Vector2Int.zero;

        for (int x = 0; x < cellsWidth; x++)
        {
            for (int y = 0; y < cellsHeight; y++)
            {
                if (_minigameCells[x, y].HasAnyRoad())
                {
                    startCell = _minigameCells[x, y];
                    startPos = new Vector2Int(x, y);
                    break;
                }
            }
            if (startCell != null) break;
        }

        if (startCell == null) return; // На поле нет проводов


        // Запускаем BFS
        Queue<Vector2Int> queue = new Queue<Vector2Int>();
        queue.Enqueue(startPos);
        startCell.SetIfConnected(true);

        while (queue.Count > 0)
        {
            Vector2Int currentPos = queue.Dequeue();
            MinigameCell currentCell = _minigameCells[currentPos.x, currentPos.y];

            // Проверяем 4 стороны
            for (int i = 0; i < 4; i++)
            {
                Vector2Int neighborPos = currentPos + directions[i];

                // Проверка границ сетки
                if (neighborPos.x < 0 || neighborPos.x >= cellsWidth
                    || neighborPos.y < 0 || neighborPos.y >= cellsHeight) continue;

                MinigameCell neighborCell = _minigameCells[neighborPos.x, neighborPos.y];

                // Если сосед уже под током или в нем нет провода - пропускаем
                if (neighborCell.GetIfConnected() || !neighborCell.HasAnyRoad()) continue;

                // ПРОВЕРКА КОННЕКТА:
                bool currentHasRoad = GetRoad(currentCell, i);
                bool neighborHasRoad = GetRoad(neighborCell, GetOppositeDirection(i));

                // Если обе дороги соединены - связь есть
                if (currentHasRoad && neighborHasRoad)
                {
                    neighborCell.SetIfConnected(true);
                    queue.Enqueue(neighborPos);
                    Debug.Log($"СОЕДИНЕНЫ ЯЧЕЙКИ С ИНДЕКСАМИ: {currentCell.Index} и {neighborCell.Index}");
                }
            }
        }

        foreach (var cell in _minigameCells)
            if (cell.GetIfConnected() && cell.HasAnyRoad())
                Debug.Log($"[{cell.Index}] y={cell.transform.position.y:F2} | U{GetRoad(cell, 0)} R{GetRoad(cell, 1)} D{GetRoad(cell, 2)} L{GetRoad(cell, 3)}");

        UpdateVisuals();
    }


    private bool GetRoad(MinigameCell cell, int direction)
    {
        switch (direction)
        {
            case 0:
                return cell.cellSpriteWithDirections.upRoad;
            case 1:
                return cell.cellSpriteWithDirections.rightRoad;
            case 2:
                return cell.cellSpriteWithDirections.downRoad;
            case 3:
                return cell.cellSpriteWithDirections.leftRoad;
            case 4:
                return false;
        }
        return false;
    }

    private int GetOppositeDirection(int direction)
    {
        switch (direction)
        {
            case 0: return 2;
            case 1: return 3;
            case 2: return 0;
            case 3: return 1;
        }
        return -1;
    }

    private void UpdateVisuals()
    {
        for (int x = 0; x < cellsWidth; x++)
        {
            for (int y = 0; y < cellsHeight; y++)
            {
                Color color = _minigameCells[x, y].GetIfConnected() ? Color.cyan : Color.white;
                _minigameCells[x, y].SetCellColor(color);
            }
        }
    }

}
