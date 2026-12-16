#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.UI;

public class MinigameLevelLoader : MonoBehaviour
{
    [Header("Настройки спавна")]
    [Tooltip("Префаб ячейки (MinigameCell)")]
    public GameObject cellPrefab;

    [Tooltip("Родительский объект с GridLayoutGroup")]
    public Transform gridContainer;


    // ЗАГРУЗКА УРОВНЯ
    public void LoadLevel(MinigameLevelDataSO levelData)
    {
        if (levelData == null || cellPrefab == null || gridContainer == null)
        {
            Debug.LogError(
                "LevelLoader: Не заданы данные уровня, префаб или контейнер!"
            );

            return;
        }

        int width = levelData.gridSizeX;
        int height = levelData.gridSizeY;

        // Проверяем размеры сетки.
        if (width <= 0 || height <= 0)
        {
            Debug.LogError("LevelLoader: Размеры сетки должны быть больше нуля!");
            return;
        }

        int expectedCellCount = width * height;

        // Проверяем массив клеток.
        if (levelData.cells == null ||
            levelData.cells.Length != expectedCellCount)
        {
            Debug.LogError(
                $"LevelLoader: Некорректный массив клеток! " +
                $"Ожидалось: {expectedCellCount}, " +
                $"получено: {(levelData.cells == null ? 0 : levelData.cells.Length)}."
            );

            return;
        }

        // Очищаем предыдущий уровень
        ClearContainer();

        // Настраиваем сетку.
        ConfigureGrid(width);

        // Создаём все клетки в порядке слева направо,
        // сверху вниз
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int index = y * width + x;

                CellData cellData = levelData.cells[index];

                GameObject go;

#if UNITY_EDITOR
                if (!Application.isPlaying)
                {
                    go = (GameObject)PrefabUtility.InstantiatePrefab(
                        cellPrefab,
                        gridContainer
                    );

                    if (go != null)
                    {
                        Undo.RegisterCreatedObjectUndo(
                            go,
                            "Create level cell"
                        );
                    }
                }
                else
                {
                    go = Instantiate(cellPrefab, gridContainer, false);
                }
#else
go = Instantiate(cellPrefab, gridContainer, false);
#endif

                if (go == null)
                {
                    Debug.LogError(
                        $"LevelLoader: Не удалось создать клетку с индексом {index}."
                    );

                    continue;
                }

                MinigameCell cell = go.GetComponent<MinigameCell>();

                if (cell == null)
                {
                    Debug.LogError(
                        $"LevelLoader: На префабе отсутствует MinigameCell! " +
                        $"Индекс клетки: {index}."
                    );

                    Destroy(go);
                    continue;
                }

                // Setup самостоятельно обработает пустую клетку.
                cell.Setup(index, cellData);
            }
        }
    }


    // НАСТРОЙКА СЕТКИ
    private void ConfigureGrid(int width)
    {
        GridLayoutGroup layoutGroup =
            gridContainer.GetComponent<GridLayoutGroup>();

        if (layoutGroup == null)
        {
            Debug.LogError(
                "LevelLoader: На gridContainer отсутствует GridLayoutGroup!"
            );

            return;
        }

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.Undo.RecordObject(layoutGroup, "Configure Minigame Grid");
        }
#endif

        layoutGroup.constraint =
            GridLayoutGroup.Constraint.FixedColumnCount;

        layoutGroup.constraintCount = width;

        layoutGroup.startCorner =
            GridLayoutGroup.Corner.UpperLeft;

        layoutGroup.startAxis =
            GridLayoutGroup.Axis.Horizontal;

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.EditorUtility.SetDirty(layoutGroup);
        }
#endif
    }


    // ОЧИСТКА СЕТКИ
    private void ClearContainer()
    {
        if (gridContainer == null)
            return;

        for (int i = gridContainer.childCount - 1; i >= 0; i--)
        {
            GameObject child = gridContainer.GetChild(i).gameObject;

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                Undo.DestroyObjectImmediate(child);
                continue;
            }
#endif

            Destroy(child);
        }
    }

}