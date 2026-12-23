using System;
using UnityEngine;

public enum SkinSelectionType
{
    Manual,
    Race,
    Big
}

[CreateAssetMenu(menuName = "Skins/Bus", fileName = "SkinBus")]
public class SkinBusSO : ScriptableObject
{
    public event Action<SkinSelectionType> OnSelectionChanged;

    public void Raise(SkinSelectionType selectionType) => OnSelectionChanged?.Invoke(selectionType);
}