
using UnityEngine;

public class SkinViewRotate : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Camera viewCamera;
    [SerializeField] private Transform model;

    [Header("Rotation")]
    [SerializeField] private float rotationSpeed = 0.3f;
    [SerializeField] private float maxXAngle = 30f;
    [SerializeField] private float maxZAngle = 30f;
    [SerializeField] private float zTiltMultiplier = 1f;

    [Header("Return")]
    [SerializeField] private float returnDelay = 2f;
    [SerializeField] private float returnSpeed = 3f;

    private Quaternion initialRotation;

    private float currentX;
    private float currentY;
    private float currentZ;

    private bool isDragging;
    private float returnTimer;

    private Vector2 lastMousePosition;

    private void Awake()
    {
        if (model == null)
            model = transform;

        if (viewCamera == null)
            viewCamera = Camera.main;

        initialRotation = model.localRotation;
    }

    public void OnPointerDown()
    {
        isDragging = true;
        returnTimer = 0f;
        lastMousePosition = Input.mousePosition;
    }

    private void Update()
    {
        if (model == null)
            return;

        if (isDragging)
        {
            if (Input.GetMouseButton(0))
            {
                RotateModel();
            }
            else
            {
                isDragging = false;
                returnTimer = 0f;
            }

            return;
        }

        returnTimer += Time.deltaTime;

        if (returnTimer >= returnDelay)
        {
            currentX = Mathf.Lerp(currentX, 0f, Time.deltaTime * returnSpeed);
            currentY = Mathf.Lerp(currentY, 0f, Time.deltaTime * returnSpeed);
            currentZ = Mathf.Lerp(currentZ, 0f, Time.deltaTime * returnSpeed);

            ApplyRotation();

            if (Mathf.Abs(currentX) < 0.01f &&
                Mathf.Abs(currentY) < 0.01f &&
                Mathf.Abs(currentZ) < 0.01f)
            {
                currentX = 0f;
                currentY = 0f;
                currentZ = 0f;
                model.localRotation = initialRotation;
            }
        }
    }

    private void RotateModel()
    {
        Vector2 mousePosition = Input.mousePosition;
        Vector2 delta = mousePosition - lastMousePosition;

        lastMousePosition = mousePosition;

        // Горизонталь: только вращение по Y.
        currentY -= delta.x * rotationSpeed;

        // Вертикаль: наклон по X и Z.
        currentX -= delta.y * rotationSpeed;
        currentX = Mathf.Clamp(currentX, 0f, maxXAngle);

        currentZ -= delta.y * rotationSpeed * zTiltMultiplier;
        currentZ = Mathf.Clamp(currentZ, -maxZAngle, maxZAngle);

        ApplyRotation();
    }

    private void ApplyRotation()
    {
        Quaternion rotation = Quaternion.Euler(
            currentX,
            currentY,
            currentZ
        );

        model.localRotation = initialRotation * rotation;
    }
}
