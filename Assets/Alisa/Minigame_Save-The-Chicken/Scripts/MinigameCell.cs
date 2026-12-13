using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class MinigameCell : MonoBehaviour, IRotatable
{
    [Header("СОСТОЯНИЕ (заполняет менеджер):")]
    public int index;
    public int Index => index;

    public CellType cellType;
    public CellSpriteWithDirections cellSpriteWithDirections;

    [SerializeField]
    private int _rotSteps; // Поворот по часовой стрелке: 0..3

    [Header("НАСТРОЙКИ ЯЧЕЙКИ:")]
    public float rotatingTime = 0.5f;
    public float rotatingDegree = 90f;

    private Image _image;
    private bool _isCurrentlyRotating;
    private bool _isConnected;

    private Image CellImage
    {
        get
        {
            if (_image == null)
                _image = GetComponentInChildren<Image>();

            return _image;
        }
    }

    // Инициализация клетки из пользовательского уровня
    public void Setup(int idx, CellData data)
    {
        if (data == null || data.cellData == null)
        {
            Initialize(
                idx,
                CellType.isNonRotatable,
                default,
                0
            );

            return;
        }

        Initialize(
            idx,
            data.cellData.cellType,
            data.cellData.cell,
            data.rotation
        );
    }

    // Старая сигнатура сохранена для совместимости
    public void Setup(CellData data)
    {
        Setup(index, data);
    }

    // Инициализация клетки при случайной генерации
    public void Init(
        int idx,
        CellType type,
        CellSpriteWithDirections data,
        int rotSteps)
    {
        Initialize(idx, type, data, rotSteps);
    }

    // Единая точка инициализации для всех типов клеток
    private void Initialize(
        int idx,
        CellType type,
        CellSpriteWithDirections data,
        int rotSteps)
    {
        index = idx;
        cellType = type;

        _rotSteps = NormalizeRotation(rotSteps);

        _isCurrentlyRotating = false;
        _isConnected = false;

        // Сохраняем исходную структуру целиком,
        // включая спрайт.
        var rotated = GridLogic.Rotate(
            data.upRoad,
            data.rightRoad,
            data.downRoad,
            data.leftRoad,
            _rotSteps
        );

        cellSpriteWithDirections = new CellSpriteWithDirections
        {
            cellSprite = data.cellSprite,

            upRoad = rotated.up,
            rightRoad = rotated.right,
            downRoad = rotated.down,
            leftRoad = rotated.left
        };

        // Пустая клетка получает null-спрайт,
        // но всё равно существует в сетке.
        if (CellImage != null)
        {
            CellImage.sprite = data.cellSprite;
            CellImage.color = Color.white;
        }

        ApplyRotation();
        SetIfConnected(false);
    }

    private int NormalizeRotation(int steps)
    {
        return ((steps % 4) + 4) % 4;
    }



    // СОСТОЯНИЕ И ПОДСВЕТКА

    public bool GetIfConnected()
    {
        return _isConnected;
    }

    public void SetIfConnected(bool connected)
    {
        _isConnected = connected;
    }

    public void SetCellColor(Color color)
    {
        if (CellImage != null)
            CellImage.color = color;
    }

    public bool HasAnyRoad()
    {
        return cellSpriteWithDirections.upRoad
            || cellSpriteWithDirections.rightRoad
            || cellSpriteWithDirections.downRoad
            || cellSpriteWithDirections.leftRoad;
    }



    // ПОВОРОТ

    private void TurnCellEndsDirections()
    {
        var rotated = GridLogic.Rotate(
            cellSpriteWithDirections.upRoad,
            cellSpriteWithDirections.rightRoad,
            cellSpriteWithDirections.downRoad,
            cellSpriteWithDirections.leftRoad,
            1
        );

        // Обновляем направления, не теряя спрайт.
        cellSpriteWithDirections = new CellSpriteWithDirections
        {
            cellSprite = cellSpriteWithDirections.cellSprite,

            upRoad = rotated.up,
            rightRoad = rotated.right,
            downRoad = rotated.down,
            leftRoad = rotated.left
        };

        _rotSteps = (_rotSteps + 1) % 4;
    }

    private void ApplyRotation()
    {
        transform.localRotation = Quaternion.Euler(
            0f,
            0f,
            -90f * _rotSteps
        );
    }

    public void TappingCell()
    {
        if (cellType == CellType.isRotatable && !_isCurrentlyRotating)
        {
            StartCoroutine(
                RotateCell(rotatingTime, rotatingDegree)
            );
        }
    }

    public IEnumerator RotateCell(float rotTime, float rotDegree)
    {
        if (_isCurrentlyRotating || cellType != CellType.isRotatable)
            yield break;

        _isCurrentlyRotating = true;

        // Сначала обновляем логические направления.
        TurnCellEndsDirections();

        // Затем пересчитываем распространение питания.
        if (MinigameManager.Instance != null)
            MinigameManager.Instance.CheckCircuit();

        Quaternion from = transform.localRotation;

        Quaternion to = from * Quaternion.Euler(
            0f,
            0f,
            -rotDegree
        );

        float elapsed = 0f;

        while (elapsed < rotTime)
        {
            elapsed += Time.unscaledDeltaTime;

            transform.localRotation = Quaternion.Slerp(
                from,
                to,
                Mathf.Clamp01(elapsed / rotTime)
            );

            yield return null;
        }

        // Фиксируем точный угол после анимации.
        ApplyRotation();

        _isCurrentlyRotating = false;
    }
}