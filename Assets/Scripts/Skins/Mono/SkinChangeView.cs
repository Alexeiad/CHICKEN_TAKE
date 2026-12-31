using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class SkinChangeView : MonoBehaviour, ISkinHandler<SkinCardData>, ISkinStrategy<SkinCardData>
{
    [Header("Data")]
    [FormerlySerializedAs("bus")]
    [SerializeField] private SkinBusSO _bus;

    [FormerlySerializedAs("catalog")]
    [SerializeField] private SkinCatalogSO _catalog;

    [Header("UI")]
    [FormerlySerializedAs("titleText")]
    [SerializeField] private TMP_Text _titleText;

    [FormerlySerializedAs("descriptionText")]
    [SerializeField] private TMP_Text _descriptionText;

    [FormerlySerializedAs("badgeSlots")]
    [SerializeField] private Image[] _badgeSlots;

    public SkinBusSO Bus => _bus;
    public ISkinStrategy<SkinCardData> Strategy => this;

    private void OnEnable()
    {
        _bus.Subscribe(HandleSelection);
    }

    // Start идёт после того, как окно полностью создано,
    // поэтому тексты уже никто не перетрёт при создании
    private void Start()
    {
        HandleSelection(_bus.CurrentSelection);
    }

    private void OnDisable()
    {
        _bus.Unsubscribe(HandleSelection);
    }

    public void HandleSelection(SkinSelectionType selection)
    {
        if (_catalog.TryGet(selection, out SkinCardData card))
            Apply(card);
    }

    public void Apply(SkinCardData card)
    {
        ShowTexts(card);
        ShowBadges(card.badges);
    }

    private void ShowTexts(SkinCardData card)
    {
        _titleText.text = card.title;
        _descriptionText.text = card.description;
    }

    private void ShowBadges(Sprite[] badges)
    {
        for (int i = 0; i < _badgeSlots.Length; i++)
        {
            Sprite badge = i < badges.Length ? badges[i] : null;
            ShowBadge(_badgeSlots[i], badge);
        }
    }

    // Нет спрайта - слот скрыт
    private void ShowBadge(Image slot, Sprite badge)
    {
        slot.sprite = badge;
        slot.gameObject.SetActive(badge);
    }
}