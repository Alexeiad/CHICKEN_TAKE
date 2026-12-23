public interface ISkinStrategy<in TItem>
{
    void Apply(TItem item);
}

public interface ISkinHandler<TItem>
{
    SkinBusSO Bus { get; }
    ISkinStrategy<TItem> Strategy { get; }
    void HandleSelection(SkinSelectionType type);
}