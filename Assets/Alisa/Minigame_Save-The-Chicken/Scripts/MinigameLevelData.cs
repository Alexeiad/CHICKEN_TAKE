using System;
using UnityEngine;

[CreateAssetMenu(fileName = "NewLevel", menuName = "Minigames/Save The Chicken/Level Data")]
public class MinigameLevelDataSO : ScriptableObject
{
    public int gridSizeX = 5;
    public int gridSizeY = 5;

    public CellData[] cells;

    public Vector2Int startPosition;
    public Vector2Int endPosition;
}

[Serializable]
public class CellData
{
    public int cellId = 0;
    public MinigameCellData cellData;
    public int rotation; // 0, 1, 2, 3
}
