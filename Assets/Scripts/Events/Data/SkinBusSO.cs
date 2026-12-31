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

    // Выбор есть всегда: пока ничего не загружено, это Manual
    public SkinSelectionType CurrentSelection { get; private set; }

    public void Subscribe(Action<SkinSelectionType> listener)
    {
        OnSelectionChanged += listener;

        // Новый подписчик сразу получает текущее состояние
        listener.Invoke(CurrentSelection);
    }

    public void Unsubscribe(Action<SkinSelectionType> listener)
    {
        OnSelectionChanged -= listener;
    }

    public void Raise(SkinSelectionType selection)
    {
        CurrentSelection = selection;
        OnSelectionChanged?.Invoke(selection);
    }
}