using System;
using UnityEngine;

[Serializable]
public struct SkinRigItem
{
    public SkinSelectionType type;
    public GameObject bodyPrefab;
}

[CreateAssetMenu(menuName = "Skins/Rig", fileName = "SkinRig")]
public class SkinRigSO : ScriptableObject
{
    public SkinRigItem[] items;

    public bool TryGet(SkinSelectionType type, out SkinRigItem item)
    {
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i].type == type)
            {
                item = items[i];
                return true;
            }
        }

        item = default;
        return false;
    }
}