using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;


//class CellDirections
//{
//    Vector2 vectorUp = Vector2.up;
//    Vector2 vectorRight = Vector2.right;
//    Vector2 vectorDown = Vector2.down;
//    Vector2 vectorLeft = Vector2.left;

//}

public enum CellType
{
    isStart,
    isEnd,
    isRotatable,
    isNonRotatable
}

public class MinigameCell : MonoBehaviour, IRotatable
{

    [Header("ИНДЕКСАЦИЯ ЯЧЕЕК:")]
    private static int nextIndex = 0;
    /*[HideInInspector] [SerializeField] */private int index;
    public int Index => index;


    [Header("НАСТРОЙКИ ЯЧЕЙКИ:")]
    public CellType cellType;
    public float rotatingTime = 0.5f;
    public float rotatingDegree = 90f;


    [Header("СПРАЙТЫ:")]
    public List<Sprite> cellAvailableSprites;

    private IRotatable.CellDirection cellDirection = IRotatable.CellDirection.vectorUp;

    private Quaternion startRotation;
    private Image spriteImage;

    private bool isCurrentlyRotating = false;


    // Сброс счетчика при запуске Play Mode в редакторе (даже без Domain Reload)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCounter()
    {
        nextIndex = 0;
    }

    // Публичный метод для ручного сброса (например, при рестарте уровня)
    public static void ResetIndex()
    {
        nextIndex = 0;
    }

    private void RandomizeCellDirection()
    {
        if (cellType == CellType.isRotatable)
        {
            int dir = Random.Range(0, 4);
            switch (dir)
            {
                case 0:
                    cellDirection = IRotatable.CellDirection.vectorUp;
                    break;
                case 1:
                    cellDirection = IRotatable.CellDirection.vectorRight;
                    break;
                case 2:
                    cellDirection = IRotatable.CellDirection.vectorDown;
                    break;
                case 3:
                    cellDirection = IRotatable.CellDirection.vectorLeft;
                    break;
                default:
                    cellDirection = IRotatable.CellDirection.vectorUp;
                    break;
            }
        }
    }

    private void SetCellType()
    {
        if (index == 0) { cellType = CellType.isStart; return; }
        if (index == 63) { cellType = CellType.isEnd; return; }

        int randIndex = Random.Range(0, 4);

        cellType = randIndex == 0 ? CellType.isNonRotatable : CellType.isRotatable;
    }

    private void SetCellSprite()
    {
        // ДОПИСАТЬ ПРОВЕРКУ НА КОЛИЧЕСТВО СПРАЙТОВ В СПИСКЕ!!!!
        if (cellAvailableSprites != null)
        {
            switch (cellType)
            {
                case CellType.isStart:
                    spriteImage.sprite = cellAvailableSprites[0];
                    break;
                case CellType.isEnd:
                    spriteImage.sprite = cellAvailableSprites[1];
                    break;
                case CellType.isRotatable:
                    int spriteIndex = Random.Range(2, 6);
                    spriteImage.sprite = cellAvailableSprites[spriteIndex];
                    break;
                case CellType.isNonRotatable:
                    spriteImage.sprite = cellAvailableSprites[6];
                    break;
            }
        }
    }

    private void Awake()
    {
        spriteImage = GetComponent<Image>();

        index = nextIndex++;

        SetCellType();
        //Debug.Log($"CELL TYPE: {cellType}");
        SetCellSprite();
        RandomizeCellDirection();

        startRotation = Quaternion.AngleAxis(90f * (int)cellDirection, Vector3.forward);

        transform.rotation = startRotation;

        //ChangeDirection(startRotation);

        Debug.Log($"StartDir: {cellDirection}");

        //CheckCorrectness();
    }

    public void TappingCell()
    {
        Debug.Log("Cell is tapped!");
        if (cellType == CellType.isRotatable && !isCurrentlyRotating)
        {
            StartCoroutine(RotateCell(rotatingTime, rotatingDegree));
        }
    }

    private IEnumerator RotateCell(float rotTime, float rotDegree)
    {
        isCurrentlyRotating = true;

        startRotation = transform.rotation;

        Quaternion targetRotation = startRotation * Quaternion.AngleAxis(rotatingDegree, Vector3.back);

        //Debug.Log(targetRotation);

        float elapsed = 0f;

        while (elapsed < rotTime)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / rotTime;

            transform.rotation = Quaternion.Slerp(startRotation, targetRotation, t);
            yield return null;
        }

        transform.rotation = targetRotation;

        isCurrentlyRotating = false;
    }
}
