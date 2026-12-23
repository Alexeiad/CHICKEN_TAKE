using System;
using UnityEngine;

[Serializable]
public struct SkinCardData
{
    public SkinSelectionType type;
    public string title;
    [TextArea] public string description;
    public Sprite[] badges;
}

[CreateAssetMenu(menuName = "Skins/Catalog", fileName = "SkinCatalog")]
public class SkinCatalogSO : ScriptableObject
{
    public SkinCardData[] cards;

    public bool TryGet(SkinSelectionType type, out SkinCardData card)
    {
        for (int i = 0; i < cards.Length; i++)
        {
            if (cards[i].type == type)
            {
                card = cards[i];
                return true;
            }
        }

        card = default;
        return false;
    }
}