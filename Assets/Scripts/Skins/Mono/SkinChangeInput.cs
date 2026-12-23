using UnityEngine;

public class SkinChangeInput : MonoBehaviour
{
    [SerializeField] private SkinBusSO bus;

    public void SelectTransport() => bus.Raise(SkinSelectionType.Manual);
    public void SelectPaint() => bus.Raise(SkinSelectionType.Race);
    public void SelectAddon() => bus.Raise(SkinSelectionType.Big);
    public void Select(SkinSelectionType type) => bus.Raise(type);
}