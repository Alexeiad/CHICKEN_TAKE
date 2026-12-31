
using UnityEngine;

public class SaveSkinBehaviour : MonoBehaviour
{
    private const string SaveKey = "SelectedSkin";

    [SerializeField] private SkinBusSO _bus;

    private void OnEnable()
    {
        _bus.OnSelectionChanged += Save;
    }

    private void OnDisable()
    {
        _bus.OnSelectionChanged -= Save;
    }

    private void Start()
    {
        Load();
    }

    private void Load()
    {
        _bus.Raise((SkinSelectionType)PlayerPrefs.GetInt(
            SaveKey,
            (int)SkinSelectionType.Manual
        ));
    }

    private void Save(SkinSelectionType selection)
    {
        PlayerPrefs.SetInt(SaveKey, (int)selection);
    }
}
