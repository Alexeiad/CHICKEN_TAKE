using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public enum CellType
{
    isStart,
    isEnd,
    isRotatable,
    isNonRotatable
}

public class MinigameCell : MonoBehaviour, IRotatable
{
    [Header("СОСТОЯНИЕ (заполняет менеджер):")]
    public int index;
    public int Index => index;
    public CellType cellType;
    public CellSpriteWithDirections cellSpriteWithDirections;
    [SerializeField] private int _rotSteps; // сколько раз повернута по часовой, 0..3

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
            if (_image == null) _image = GetComponentInChildren<Image>();
            return _image;
        }
    }

    // Вызывается менеджером при генерации (работает и в редакторе)
    public void Init(int idx, CellType type, CellSpriteWithDirections data, int rotSteps)
    {
        index = idx;
        cellType = type;
        cellSpriteWithDirections = data;
        _rotSteps = 0;
        _isConnected = false;

        CellImage.sprite = data.cellSprite;
        CellImage.color = Color.white;

        for (int i = 0; i < rotSteps; i++) TurnCellEndsDirections();
        ApplyRotation();
    }

    public bool GetIfConnected() => _isConnected;
    public void SetIfConnected(bool connected) => _isConnected = connected;
    public void SetCellColor(Color color) => CellImage.color = color;

    public bool HasAnyRoad()
    {
        return cellSpriteWithDirections.upRoad
            || cellSpriteWithDirections.rightRoad
            || cellSpriteWithDirections.downRoad
            || cellSpriteWithDirections.leftRoad;
    }

    // Поворот по часовой: что было слева, становится сверху
    private void TurnCellEndsDirections()
    {
        bool temp = cellSpriteWithDirections.upRoad;

        cellSpriteWithDirections.upRoad = cellSpriteWithDirections.leftRoad;
        cellSpriteWithDirections.leftRoad = cellSpriteWithDirections.downRoad;
        cellSpriteWithDirections.downRoad = cellSpriteWithDirections.rightRoad;
        cellSpriteWithDirections.rightRoad = temp;

        _rotSteps = (_rotSteps + 1) % 4;
    }

    private void ApplyRotation()
    {
        transform.localRotation = Quaternion.Euler(0f, 0f, -90f * _rotSteps);
    }

    public void TappingCell()
    {
        if (cellType == CellType.isRotatable && !_isCurrentlyRotating)
            StartCoroutine(RotateCell(rotatingTime, rotatingDegree));
    }

    public IEnumerator RotateCell(float rotTime, float rotDegree)
    {
        _isCurrentlyRotating = true;

        // Логика обновляется сразу, анимация догоняет
        TurnCellEndsDirections();
        MinigameManager.Instance.CheckCircuit();

        Quaternion from = transform.localRotation;
        Quaternion to = from * Quaternion.Euler(0f, 0f, -rotDegree);

        float elapsed = 0f;
        while (elapsed < rotTime)
        {
            elapsed += Time.unscaledDeltaTime;
            transform.localRotation = Quaternion.Slerp(from, to, Mathf.Clamp01(elapsed / rotTime));
            yield return null;
        }

        ApplyRotation(); // точная фиксация
        _isCurrentlyRotating = false;
    }
}