using Zenject;

/// <summary>
/// Единая точка "кто сейчас игрок": сначала пеший, если он выключен - игрок в транспорте.
/// </summary>
public class CurrentPlayer
{
    private readonly Player _player;
    private readonly VehicleEntity _vehicle;

    public CurrentPlayer(Player player, [InjectOptional] VehicleEntity vehicle = null)
    {
        _player = player;
        _vehicle = vehicle;
    }

    public Player Get()
    {
        if (_player != null && _player.gameObject.activeInHierarchy)
            return _player;

        if (_vehicle == null)
            return null;

        Player driver = _vehicle.GetComponentInChildren<Player>();
        if (driver != null)
            return driver;

        return _vehicle.transform.root.GetComponentInChildren<Player>();
    }
}