using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public enum CellType
{
    isStart,
    isEnd,
    isRotatable,
    isNonRotatable
}

//public class EndsDirections
//{
//    bool top;
//    bool right;
//    bool bottom;
//    bool left;

//    public EndsDirections(bool top, bool right, bool bottom, bool left)
//    {
//        this.top = top;
//        this.right = right;
//        this.bottom = bottom;
//        this.left = left;
//    }
//}

public class MinigameCell : MonoBehaviour, IRotatable
{

    [Header("ИНДЕКСАЦИЯ ЯЧЕЕК:")]
    private static int _nextIndex = 0;
    public int _index;
    public int Index => _index;


    [Header("НАСТРОЙКИ ЯЧЕЙКИ:")]
    public CellType cellType;
    public float rotatingTime = 0.5f;
    public float rotatingDegree = 90f;


    [Header("СПРАЙТ ЯЧЕЙКИ С НАПРАВЛЕНИЯМИ ДОРОГИ:")]
    public CellSpriteWithDirections cellSpriteWithDirections;

    private IRotatable.CellDirection _cellDirection = IRotatable.CellDirection.vectorUp;

    //// Направления: 0-Верх, 1-Право, 2-Низ, 3-Лево
    //public Vector2Int[] directions = {
    //    new Vector2Int(0, 1),  // Up
    //    new Vector2Int(1, 0),  // Right
    //    new Vector2Int(0, -1), // Down
    //    new Vector2Int(-1, 0)  // Left
    //};

    private Quaternion _startRotation;
    private Image _spriteImage;

    private bool _isCurrentlyRotating = false;

    private bool _isLastCell = false;

    private bool _isConnected = false;

    //private EndsDirections endsDirections;


    // Сброс счетчика при запуске Play Mode в редакторе (даже без Domain Reload)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCounter()
    {
        _nextIndex = 0;
    }

    // Публичный метод для ручного сброса (например, при рестарте уровня)
    public static void ResetIndex()
    {
        _nextIndex = 0;
    }

    public void SetLastCell()
    {
        _isLastCell = true;
    }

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
        _spriteImage.color = color;
    }

    public bool HasAnyRoad()
    {
        if (cellSpriteWithDirections.upRoad == true ||
            cellSpriteWithDirections.rightRoad == true ||
            cellSpriteWithDirections.downRoad == true ||
            cellSpriteWithDirections.leftRoad == true) return true;

        return false;
    }

    public void SetRandomCellSpriteWithDirections()
    {
        SetCellType();

        CellSpriteWithDirections spriteWithDirections;

        switch (cellType)
        {
            case CellType.isRotatable:
            default:
                int rand = UnityEngine.Random.Range(0, 4);
                switch (rand)
                {
                    case 0:
                    default:
                        spriteWithDirections = MinigameManager.Instance.cellsWithDirections.straightCell;
                        break;
                    case 1:
                        spriteWithDirections = MinigameManager.Instance.cellsWithDirections.turnCell;
                        break;
                    case 2:
                        spriteWithDirections = MinigameManager.Instance.cellsWithDirections.tcrossCell;
                        break;
                    case 3:
                        spriteWithDirections = MinigameManager.Instance.cellsWithDirections.xcrossCell;
                        break;
                }
                break;
            case CellType.isNonRotatable:
                spriteWithDirections = MinigameManager.Instance.cellsWithDirections.emptyCell;
                break;
            case CellType.isStart:
                spriteWithDirections = MinigameManager.Instance.cellsWithDirections.startCell;
                break;
            case CellType.isEnd:
                spriteWithDirections = MinigameManager.Instance.cellsWithDirections.endCell;
                break;
        }

        cellSpriteWithDirections = spriteWithDirections;

        SetCellSprite();
    }




    private void RandomizeCellDirection()
    {
        if (cellType == CellType.isRotatable)
        {
            int dir = Random.Range(0, 4);
            switch (dir)
            {
                case 0:
                    _cellDirection = IRotatable.CellDirection.vectorUp;
                    break;
                case 1:
                    _cellDirection = IRotatable.CellDirection.vectorRight;
                    break;
                case 2:
                    _cellDirection = IRotatable.CellDirection.vectorDown;
                    break;
                case 3:
                    _cellDirection = IRotatable.CellDirection.vectorLeft;
                    break;
                default:
                    _cellDirection = IRotatable.CellDirection.vectorUp;
                    break;
            }
        }
    }

    private void SetCellType()
    {
        if (_index == 0) { cellType = CellType.isStart; return; }
        if (_isLastCell) { cellType = CellType.isEnd; return; }

        int randIndex = Random.Range(0, 4);

        cellType = randIndex == 0 ? CellType.isNonRotatable : CellType.isRotatable;
    }

    private void TurnCellEndsDirections()
    {
        bool temp = cellSpriteWithDirections.upRoad;

        cellSpriteWithDirections.upRoad = cellSpriteWithDirections.leftRoad;
        cellSpriteWithDirections.leftRoad = cellSpriteWithDirections.downRoad;
        cellSpriteWithDirections.downRoad = cellSpriteWithDirections.rightRoad;
        cellSpriteWithDirections.rightRoad = temp;
    }

    private void SetCellSprite()
    {
        _spriteImage.sprite = cellSpriteWithDirections.cellSprite;
    }

    private void Awake()
    {
        _spriteImage = GetComponent<Image>();

        _index = _nextIndex++;

        
        //SetCellEndsDirections();
        //Debug.Log($"CELL TYPE: {cellType}");
        
        //RandomizeCellDirection();

        _startRotation = Quaternion.AngleAxis(90f * (int)_cellDirection, Vector3.forward);

        transform.rotation = _startRotation;

        //ChangeDirection(startRotation);

        Debug.Log($"StartDir: {_cellDirection}");

        //CheckCorrectness();
    }

    public void TappingCell()
    {
        Debug.Log("Cell is tapped!");

        if (cellType == CellType.isRotatable && !_isCurrentlyRotating)
        {
            StartCoroutine(RotateCell(rotatingTime, rotatingDegree));
        }
    }

    public IEnumerator RotateCell(float rotTime, float rotDegree)
    {
        _isCurrentlyRotating = true;

        TurnCellEndsDirections();

        MinigameManager.Instance.CheckCircuit();

        _startRotation = transform.rotation;

        Quaternion targetRotation = _startRotation * Quaternion.AngleAxis(rotatingDegree, Vector3.back);

        //Debug.Log(targetRotation);

        float elapsed = 0f;

        while (elapsed < rotTime)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / rotTime;

            transform.rotation = Quaternion.Slerp(_startRotation, targetRotation, t);
            yield return null;
        }

        transform.rotation = targetRotation;

        _isCurrentlyRotating = false;
    }
}
