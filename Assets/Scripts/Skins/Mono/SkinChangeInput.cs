using System;
using UnityEngine;

public class SkinChangeInput : MonoBehaviour
{
    private static readonly int SelectionCount =
        Enum.GetValues(typeof(SkinSelectionType)).Length;

    [SerializeField] private SkinBusSO _bus;

    public void Next()
    {
        Shift(1);
    }

    public void Previous()
    {
        Shift(-1);
    }

    // Свой индекс не храним: текущий выбор знает шина
    private void Shift(int step)
    {
        int index = ((int)_bus.CurrentSelection + step + SelectionCount) % SelectionCount;

        _bus.Raise((SkinSelectionType)index);
    }
}