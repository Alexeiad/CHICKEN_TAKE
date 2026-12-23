using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SkinChangeView : MonoBehaviour, ISkinHandler<SkinCardData>
{
    [SerializeField] private SkinBusSO bus;
    [SerializeField] private SkinCatalogSO catalog;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text descriptionText;
    [SerializeField] private Image[] badgeSlots;

    public SkinBusSO Bus => bus;
    public ISkinStrategy<SkinCardData> Strategy { get; private set; }

    private void Awake() => Strategy = new CardStrategy(this);

    private void OnEnable()
    {
        if (bus != null)
            bus.OnSelectionChanged += HandleSelection;
    }

    private void OnDisable()
    {
        if (bus != null)
            bus.OnSelectionChanged -= HandleSelection;
    }

    public void HandleSelection(SkinSelectionType type)
    {
        if (catalog != null && catalog.TryGet(type, out var card))
            Strategy.Apply(card);
    }

    private sealed class CardStrategy : ISkinStrategy<SkinCardData>
    {
        private readonly SkinChangeView _owner;
        public CardStrategy(SkinChangeView owner) => _owner = owner;

        public void Apply(SkinCardData card)
        {
            if (_owner.titleText != null) _owner.titleText.text = card.title;
            if (_owner.descriptionText != null) _owner.descriptionText.text = card.description;

            if (_owner.badgeSlots == null) return;
            for (int i = 0; i < _owner.badgeSlots.Length; i++)
            {
                var slot = _owner.badgeSlots[i];
                if (slot == null) continue;

                bool hasSprite = card.badges != null && i < card.badges.Length && card.badges[i] != null;
                slot.gameObject.SetActive(hasSprite);
                if (hasSprite) slot.sprite = card.badges[i];
            }
        }
    }
}