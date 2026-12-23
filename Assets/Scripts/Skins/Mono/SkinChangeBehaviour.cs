using UnityEngine;

public class SkinChangeBehaviour : MonoBehaviour, ISkinHandler<SkinRigItem>
{
    [SerializeField] private SkinBusSO bus;
    [SerializeField] private SkinRigSO rig;
    [SerializeField] private SkinSelectionType initialType = SkinSelectionType.Manual;

    public SkinBusSO Bus => bus;
    public ISkinStrategy<SkinRigItem> Strategy { get; private set; }

    private GameObject _currentBody;

    private void Awake() => Strategy = new RigStrategy(this);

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

    private void Start() => HandleSelection(initialType);

    public void HandleSelection(SkinSelectionType type)
    {
        if (rig != null && rig.TryGet(type, out var item))
            Strategy.Apply(item);
    }

    private sealed class RigStrategy : ISkinStrategy<SkinRigItem>
    {
        private readonly SkinChangeBehaviour _owner;
        public RigStrategy(SkinChangeBehaviour owner) => _owner = owner;

        public void Apply(SkinRigItem item)
        {
            if (_owner._currentBody != null)
                Destroy(_owner._currentBody);

            if (item.bodyPrefab != null)
                _owner._currentBody = Instantiate(item.bodyPrefab, _owner.transform);
        }
    }
}