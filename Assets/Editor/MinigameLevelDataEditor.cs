#if UNITY_EDITOR

using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(MinigameLevelDataSO))]
public class MinigameLevelDataEditor : Editor
{
    private Vector2 _scrollPos;

    private MinigameCellData _fillTile;

    private MinigameLevelDataSO Level => (MinigameLevelDataSO)target;

    private string SelKey => "LevelSel_" + Level.GetInstanceID();

    private Vector2Int Selected
    {
        get => new Vector2Int(
            EditorPrefs.GetInt(SelKey + "_x", -1),
            EditorPrefs.GetInt(SelKey + "_y", -1)
        );

        set
        {
            EditorPrefs.SetInt(SelKey + "_x", value.x);
            EditorPrefs.SetInt(SelKey + "_y", value.y);
        }
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        EditorGUILayout.PropertyField(
            serializedObject.FindProperty("gridSizeX")
        );

        EditorGUILayout.PropertyField(
            serializedObject.FindProperty("gridSizeY")
        );

        // Координаты START и END задаются автоматически
        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.PropertyField(
                serializedObject.FindProperty("startPosition")
            );

            EditorGUILayout.PropertyField(
                serializedObject.FindProperty("endPosition")
            );
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Сетка уровня", EditorStyles.boldLabel);

        DrawGrid();
        DrawSelectedCellPanel();
        DrawFillPanel();

        EditorGUILayout.Space();

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Очистить сетку"))
                ClearGrid();

            if (GUILayout.Button("Проверить решаемость"))
                ValidateLevel();
        }

        serializedObject.ApplyModifiedProperties();

        // Автоматически определяем координаты после изменений Inspector
        SyncStartEndPositions();

        serializedObject.Update();

        DrawStartEndWarnings();
    }


    // АВТОМАТИЧЕСКОЕ ОПРЕДЕЛЕНИЕ START И END
    private void SyncStartEndPositions()
    {
        if (Level.gridSizeX <= 0 || Level.gridSizeY <= 0)
            return;

        if (Level.cells == null)
            return;

        int startCount = 0;
        int endCount = 0;

        Vector2Int foundStart = new Vector2Int(-1, -1);
        Vector2Int foundEnd = new Vector2Int(-1, -1);

        int expectedSize = Level.gridSizeX * Level.gridSizeY;

        int count = Mathf.Min(
            Level.cells.Length,
            expectedSize
        );

        for (int i = 0; i < count; i++)
        {
            CellData cell = Level.cells[i];

            if (cell == null || cell.cellData == null)
                continue;

            int x = i % Level.gridSizeX;
            int y = i / Level.gridSizeX;

            switch (cell.cellData.cellType)
            {
                case CellType.isStart:
                    startCount++;
                    foundStart = new Vector2Int(x, y);
                    break;

                case CellType.isEnd:
                    endCount++;
                    foundEnd = new Vector2Int(x, y);
                    break;
            }
        }

        // Координаты действительны только при наличии
        // ровно одного соответствующего тайла.

        Vector2Int newStart = startCount == 1
            ? foundStart
            : new Vector2Int(-1, -1);

        Vector2Int newEnd = endCount == 1
            ? foundEnd
            : new Vector2Int(-1, -1);

        // Не записываем объект без необходимости.
        if (Level.startPosition == newStart &&
            Level.endPosition == newEnd)
        {
            return;
        }

        Undo.RecordObject(
            Level,
            "Update START and END positions"
        );

        Level.startPosition = newStart;
        Level.endPosition = newEnd;

        EditorUtility.SetDirty(Level);
    }


    // ПРЕДУПРЕЖДЕНИЯ О START И END
    private void DrawStartEndWarnings()
    {
        if (Level.gridSizeX <= 0 || Level.gridSizeY <= 0)
        {
            EditorGUILayout.HelpBox(
                "Размеры сетки должны быть больше нуля.",
                MessageType.Warning
            );

            return;
        }

        int startCount = 0;
        int endCount = 0;

        if (Level.cells != null)
        {
            foreach (CellData cell in Level.cells)
            {
                if (cell == null || cell.cellData == null)
                    continue;

                if (cell.cellData.cellType == CellType.isStart)
                    startCount++;

                if (cell.cellData.cellType == CellType.isEnd)
                    endCount++;
            }
        }

        if (startCount == 0)
        {
            EditorGUILayout.HelpBox(
                "На уровне отсутствует тайл START.",
                MessageType.Warning
            );
        }
        else if (startCount > 1)
        {
            EditorGUILayout.HelpBox(
                $"Найдено несколько тайлов START: {startCount}. " +
                "Оставь только один.",
                MessageType.Warning
            );
        }

        if (endCount == 0)
        {
            EditorGUILayout.HelpBox(
                "На уровне отсутствует тайл END.",
                MessageType.Warning
            );
        }
        else if (endCount > 1)
        {
            EditorGUILayout.HelpBox(
                $"Найдено несколько тайлов END: {endCount}. " +
                "Оставь только один.",
                MessageType.Warning
            );
        }
    }


    // ОТОБРАЖЕНИЕ ВЫБРАННОЙ ЯЧЕЙКИ
    private void DrawSelectedCellPanel()
    {
        Vector2Int sel = Selected;

        if (sel.x < 0 || sel.y < 0 ||
            sel.x >= Level.gridSizeX ||
            sel.y >= Level.gridSizeY)
        {
            EditorGUILayout.HelpBox(
                "Кликни по ячейке в сетке, чтобы редактировать её.",
                MessageType.Info
            );

            return;
        }

        int idx = sel.y * Level.gridSizeX + sel.x;

        if (Level.cells == null || idx >= Level.cells.Length)
            return;

        SerializedProperty cellsProp =
            serializedObject.FindProperty("cells");

        SerializedProperty prop =
            cellsProp.GetArrayElementAtIndex(idx);

        EditorGUILayout.Space();

        EditorGUILayout.LabelField(
            $"Ячейка [{sel.x},{sel.y}] — индекс {idx}",
            EditorStyles.boldLabel
        );

        SerializedProperty cellProp =
            prop.FindPropertyRelative("cellData");

        cellProp.objectReferenceValue =
            EditorGUILayout.ObjectField(
                "Тайл (шаблон)",
                cellProp.objectReferenceValue,
                typeof(MinigameCellData),
                false
            );

        SerializedProperty rot =
            prop.FindPropertyRelative("rotation");

        rot.intValue = Mathf.Clamp(
            EditorGUILayout.IntSlider(
                "Начальный поворот",
                rot.intValue,
                0,
                3
            ),
            0,
            3
        );

        EditorGUILayout.HelpBox(
            "Спрайт в сетке автоматически отображается с учётом начального поворота.",
            MessageType.None
        );
    }


    // ПАНЕЛЬ МАССОВОГО ЗАПОЛНЕНИЯ
    private void DrawFillPanel()
    {
        EditorGUILayout.Space(10);

        EditorGUILayout.LabelField(
            "Массовое заполнение сетки",
            EditorStyles.boldLabel
        );

        _fillTile = (MinigameCellData)EditorGUILayout.ObjectField(
            "Тайл для заполнения",
            _fillTile,
            typeof(MinigameCellData),
            false
        );

        EditorGUILayout.Space(3);

        using (new EditorGUI.DisabledScope(_fillTile == null))
        {
            if (GUILayout.Button(
                "Заливка пустых ячеек выбранным тайлом",
                GUILayout.Height(28)))
            {
                FillEmptyCells();
            }
        }
    }



    // ЗАПОЛНЕНИЕ ПУСТЫХ ЯЧЕЕК
    private void FillEmptyCells()
    {
        if (_fillTile == null)
        {
            EditorUtility.DisplayDialog(
                "Тайл не выбран",
                "Сначала выбери MinigameCellData для заполнения.",
                "Ок"
            );

            return;
        }

        EnsureGridSize();

        Undo.RecordObject(Level, "Fill empty cells");

        int filledCount = 0;

        for (int i = 0; i < Level.cells.Length; i++)
        {
            CellData cell = Level.cells[i];

            if (cell != null && cell.cellData != null)
                continue;

            if (cell == null)
            {
                cell = new CellData();
                Level.cells[i] = cell;
            }

            cell.cellData = _fillTile;
            cell.rotation = 0;

            filledCount++;
        }

        EditorUtility.SetDirty(Level);

        serializedObject.Update();

        EditorUtility.DisplayDialog(
            "Заполнение завершено",
            $"Заполнено ячеек: {filledCount}",
            "Ок"
        );

        Repaint();
    }


    // ПРОВЕРКА И РАЗМЕР МАССИВА
    private void EnsureGridSize()
    {
        int expectedSize = Level.gridSizeX * Level.gridSizeY;

        if (Level.cells == null ||
            Level.cells.Length != expectedSize)
        {
            Undo.RecordObject(Level, "Resize level grid");

            CellData[] newCells = new CellData[expectedSize];

            if (Level.cells != null)
            {
                System.Array.Copy(
                    Level.cells,
                    newCells,
                    Mathf.Min(Level.cells.Length, expectedSize)
                );
            }

            for (int i = 0; i < expectedSize; i++)
            {
                if (newCells[i] == null)
                    newCells[i] = new CellData();
            }

            Level.cells = newCells;

            EditorUtility.SetDirty(Level);

            serializedObject.Update();
        }
    }


    // ВИЗУАЛЬНАЯ СЕТКА
    private void DrawGrid()
    {
        if (Level.gridSizeX <= 0 || Level.gridSizeY <= 0)
        {
            EditorGUILayout.HelpBox(
                "Ширина и высота должны быть больше 0!",
                MessageType.Warning
            );

            return;
        }

        EnsureGridSize();

        _scrollPos = EditorGUILayout.BeginScrollView(
            _scrollPos,
            GUILayout.Height(260)
        );

        Vector2Int sel = Selected;

        for (int y = 0; y < Level.gridSizeY; y++)
        {
            EditorGUILayout.BeginHorizontal();

            for (int x = 0; x < Level.gridSizeX; x++)
            {
                int idx = y * Level.gridSizeX + x;

                CellData cell = Level.cells[idx];

                bool isSelected = sel.x == x && sel.y == y;

                DrawCellButton(cell, x, y, isSelected);
            }

            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.EndScrollView();
    }



    // ОТРИСОВКА ОДНОЙ ЯЧЕЙКИ
    private void DrawCellButton(
        CellData cell,
        int x,
        int y,
        bool isSelected)
    {
        const float cellSize = 42f;
        const float spritePadding = 4f;

        Rect rect = GUILayoutUtility.GetRect(
            cellSize,
            cellSize,
            GUILayout.Width(cellSize),
            GUILayout.Height(cellSize)
        );

        Color backgroundColor = new Color(0.2f, 0.2f, 0.2f);

        if (isSelected)
            backgroundColor = new Color(0.1f, 0.45f, 0.5f);

        EditorGUI.DrawRect(rect, backgroundColor);

        Sprite sprite = null;
        int rotation = 0;

        if (cell != null && cell.cellData != null)
        {
            sprite = cell.cellData.cell.cellSprite;
            rotation = cell.rotation;
        }

        if (sprite != null)
        {
            Texture2D preview = AssetPreview.GetAssetPreview(sprite);

            if (preview == null)
                preview = AssetPreview.GetMiniThumbnail(sprite);

            if (preview != null)
            {
                Rect spriteRect = new Rect(
                    rect.x + spritePadding,
                    rect.y + spritePadding,
                    rect.width - spritePadding * 2,
                    rect.height - spritePadding * 2
                );

                Matrix4x4 oldMatrix = GUI.matrix;

                GUIUtility.RotateAroundPivot(
                    rotation * 90f,
                    rect.center
                );

                GUI.DrawTexture(
                    spriteRect,
                    preview,
                    ScaleMode.ScaleToFit,
                    true
                );

                GUI.matrix = oldMatrix;
            }
        }
        else
        {
            GUI.Label(
                rect,
                "·",
                new GUIStyle(EditorStyles.centeredGreyMiniLabel)
                {
                    fontSize = 20
                }
            );
        }

        if (isSelected)
        {
            const float borderSize = 2f;

            Color borderColor = Color.cyan;

            EditorGUI.DrawRect(
                new Rect(rect.x, rect.y, rect.width, borderSize),
                borderColor
            );

            EditorGUI.DrawRect(
                new Rect(rect.x, rect.yMax - borderSize,
                    rect.width, borderSize),
                borderColor
            );

            EditorGUI.DrawRect(
                new Rect(rect.x, rect.y,
                    borderSize, rect.height),
                borderColor
            );

            EditorGUI.DrawRect(
                new Rect(rect.xMax - borderSize, rect.y,
                    borderSize, rect.height),
                borderColor
            );
        }

        if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
        {
            Selected = new Vector2Int(x, y);
            GUI.changed = true;
        }
    }


    // ОЧИСТКА СЕТКИ
    private void ClearGrid()
    {
        if (!EditorUtility.DisplayDialog(
            "Очистить сетку?",
            "Все данные будут удалены. Продолжить?",
            "Да",
            "Отмена"))
        {
            return;
        }

        EnsureGridSize();

        Undo.RecordObject(Level, "Clear grid");

        for (int i = 0; i < Level.cells.Length; i++)
        {
            Level.cells[i] = new CellData();
        }

        EditorUtility.SetDirty(Level);

        serializedObject.Update();
    }


    // ПРОВЕРКА РЕШАЕМОСТИ
    private void ValidateLevel()
    {
        if (Level.gridSizeX <= 0 || Level.gridSizeY <= 0)
        {
            EditorUtility.DisplayDialog(
                "Ошибка",
                "Размеры сетки должны быть больше нуля.",
                "Ок"
            );

            return;
        }

        EnsureGridSize();

        // Перед проверкой обновляем координаты START и END
        SyncStartEndPositions();

        if (Level.startPosition.x < 0 ||
            Level.startPosition.y < 0 ||
            Level.startPosition.x >= Level.gridSizeX ||
            Level.startPosition.y >= Level.gridSizeY)
        {
            EditorUtility.DisplayDialog(
                "Ошибка",
                "Не удалось определить START. " +
                "Убедись, что на сетке находится ровно один тайл START.",
                "Ок"
            );

            return;
        }

        if (Level.endPosition.x < 0 ||
            Level.endPosition.y < 0 ||
            Level.endPosition.x >= Level.gridSizeX ||
            Level.endPosition.y >= Level.gridSizeY)
        {
            EditorUtility.DisplayDialog(
                "Ошибка",
                "Не удалось определить END. " +
                "Убедись, что на сетке находится ровно один тайл END.",
                "Ок"
            );

            return;
        }

        var roads = new (bool, bool, bool, bool)[
            Level.gridSizeX,
            Level.gridSizeY
        ];

        for (int y = 0; y < Level.gridSizeY; y++)
        {
            for (int x = 0; x < Level.gridSizeX; x++)
            {
                CellData c = Level.cells[
                    y * Level.gridSizeX + x
                ];

                if (c == null || c.cellData == null)
                {
                    roads[x, y] = (false, false, false, false);
                    continue;
                }

                var d = c.cellData;

                roads[x, y] = GridLogic.Rotate(
                    d.cell.upRoad,
                    d.cell.rightRoad,
                    d.cell.downRoad,
                    d.cell.leftRoad,
                    c.rotation
                );
            }
        }

        bool ok = GridLogic.Validate(
            roads,
            Level.startPosition,
            Level.endPosition
        );

        EditorUtility.DisplayDialog(
            ok ? "Уровень решаем" : "Уровень НЕ решаем",

            ok
                ? "Существует непрерывный путь от START до END. Тупики и дополнительные ответвления разрешены."
                : "Нет непрерывного пути от START до END. Проверь соединения дорог.",

            "Ок"
        );
    }
}

#endif
