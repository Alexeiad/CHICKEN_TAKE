using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "NewCell", menuName = "Minigames/Save The Chicken/Cell Data")]
public class MinigameCellData : ScriptableObject
{
    public CellSpriteWithDirections cell;
    public CellType cellType;
}

[Serializable]
public struct CellSpriteWithDirections
{
    public Sprite cellSprite;

    public bool upRoad;
    public bool rightRoad;
    public bool downRoad;
    public bool leftRoad;
}

public enum CellType
{
    isStart,
    isEnd,
    isRotatable,
    isNonRotatable
}