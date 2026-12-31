using System.Linq;
using FMODUnity;
using UnityEngine;
using Zenject;

public class VehicleSpawner : MonoBehaviour
{
    // Все ссылки внутри транспорта, собираются один раз
    private readonly struct VehicleParts
    {
        public readonly PrometeoCarController[] Controllers;
        public readonly Rigidbody[] Rigidbodies;
        public readonly WheelCollider[] Wheels;
        public readonly Transform Body;

        public VehicleParts(GameObject vehicle)
        {
            VehicleEntity entity = vehicle.GetComponentInChildren<VehicleEntity>(true);

            Controllers = entity.GetComponentsInChildren<PrometeoCarController>(true);
            Rigidbodies = entity.GetComponentsInChildren<Rigidbody>(true);
            Wheels = entity.GetComponentsInChildren<WheelCollider>(true);
            Body = Controllers[0].transform;
        }
    }

    // Чем отличаются состояния друг от друга
    private readonly struct Mode
    {
        public readonly Player.VehicleState PlayerState;
        public readonly Transform ZoneCenter;

        public bool IsDriving => PlayerState == Player.VehicleState.InVehicle;

        public Mode(Player.VehicleState playerState, Transform zoneCenter)
        {
            PlayerState = playerState;
            ZoneCenter = zoneCenter;
        }
    }

    private const float ParkingBrakeTorque = 10000f;

    [Header("Vehicle")]
    [SerializeField] private GameObject _vehicleObject;

    [Header("Interaction")]
    [SerializeField] private float _interactionDistance = 2f;
    [SerializeField] private KeyCode _interactionKey = KeyCode.E;

    [Header("Interaction UI")]
    [SerializeField] private PlayerInteractionZoneSO _interactionZone;

    [Header("Skin")]
    [SerializeField] private SkinBusSO _skinBus;

    [Header("Audio")]
    [SerializeField] private EventReference _interactionEvent;

    private Player _player;
    private VehicleParts _vehicle;
    private Player _driver;
    private bool _skinChanged;

    private Mode _notSpawned; // пешком, транспорта ещё нет: зона у точки спавна
    private Mode _parked;     // пешком, транспорт стоит: зона вокруг него
    private Mode _driving;    // за рулём: E выходит
    private Mode _current;

    private bool _isInZone;

    [Inject]
    public void Construct(Player player)
    {
        _player = player;
    }

    // ---------- Инициализация ----------

    private void Awake()
    {
        _vehicle = new VehicleParts(_vehicleObject);

        _notSpawned = new Mode(Player.VehicleState.NotInVehicle, transform);
        _parked = new Mode(Player.VehicleState.NotInVehicle, _vehicle.Body);
        _driving = new Mode(Player.VehicleState.InVehicle, _vehicle.Body);

        _driver = FindDriver();
    }

    private void OnEnable()
    {
        _skinBus.Subscribe(OnSkinChanged);
    }

    private void OnDisable()
    {
        _skinBus.Unsubscribe(OnSkinChanged);
    }

    private void Start()
    {
        SetMode(GetStartMode());
    }

    private Mode GetStartMode()
    {
        if (_player.State == Player.VehicleState.InVehicle)
            return _driving;

        return _vehicleObject.activeInHierarchy ? _parked : _notSpawned;
    }

    // ---------- Скин ----------

    // Только помечаем: скрипт, который включает скин, может получить событие позже нас
    private void OnSkinChanged(SkinSelectionType selection)
    {
        _skinChanged = true;
    }

    // Включённый скин, а если всё выключено, то остаётся текущий водитель
    private Player FindDriver()
    {
        Transform root = _vehicleObject.transform;

        return _vehicleObject.GetComponentInChildren<VehicleEntity>(true)
            .GetComponentsInChildren<Player>(true)
            .OrderByDescending(player => IsSwitchedOn(player.transform.parent, root))
            .ThenByDescending(player => player.gameObject.activeSelf)
            .ThenByDescending(player => player == _driver)
            .First();
    }

    // Проверяем только объекты внутри машины: сама она может быть ещё не заспавнена
    private static bool IsSwitchedOn(Transform target, Transform root)
    {
        for (; target != root; target = target.parent)
        {
            if (!target.gameObject.activeSelf)
                return false;
        }

        return true;
    }

    // ---------- Автомат ----------

    private void Update()
    {
        if (GameState.IsPaused || InformationPointView.BlocksGameplayInput)
            return;

        if (_skinChanged)
            SetMode(_current);

        if (!_current.IsDriving)
            SetInteractionZone(IsPlayerNear());

        if (!Input.GetKeyDown(_interactionKey))
            return;

        if (_current.IsDriving)
            ExitVehicle();
        else if (_isInZone)
            EnterVehicle();
    }

    private void EnterVehicle()
    {
        SetMode(_driving);
        PlayInteractionSound();
    }

    private void ExitVehicle()
    {
        // Ставим пешего игрока у двери, пока он ещё выключен
        _player.transform.position = GetExitPosition();

        SetMode(_parked);
        PlayInteractionSound();
    }

    private void SetMode(Mode mode)
    {
        _current = mode;
        bool driving = mode.IsDriving;

        if (driving)
        {
            SpawnVehicle();
            SetInteractionZone(false);
        }

        // Не держим старую ссылку: при смене скина водителя могли уничтожить
        _driver = FindDriver();
        _skinChanged = false;

        _player.gameObject.SetActive(!driving);
        _driver.gameObject.SetActive(driving);
        _driver.enabled = driving;
        PlayerFootstepAudio.isOnSeat = driving;
        SetVehicleControl(driving);

        // После включения объектов, чтобы у водителя уже отработал Awake
        _player.SetVehicleState(mode.PlayerState);
        _driver.SetVehicleState(mode.PlayerState);
    }

    // ---------- Транспорт ----------

    private void SpawnVehicle()
    {
        if (_vehicleObject.activeInHierarchy)
            return;

        Vector3 position = transform.position;
        position.y = _vehicleObject.transform.position.y;

        _vehicleObject.transform.SetPositionAndRotation(position, transform.rotation);
        _vehicleObject.SetActive(true);
    }

    private void SetVehicleControl(bool driving)
    {
        foreach (PrometeoCarController controller in _vehicle.Controllers)
            controller.enabled = driving;

        foreach (WheelCollider wheel in _vehicle.Wheels)
        {
            wheel.motorTorque = 0f;
            wheel.steerAngle = 0f;
            wheel.brakeTorque = driving ? 0f : ParkingBrakeTorque;
        }

        if (driving)
            return;

        foreach (Rigidbody body in _vehicle.Rigidbodies)
        {
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.Sleep();
        }
    }

    // ---------- Взаимодействие ----------

    private bool IsPlayerNear()
    {
        Vector3 offset = _player.transform.position - _current.ZoneCenter.position;
        offset.y = 0f;

        return offset.magnitude <= _interactionDistance;
    }

    private Vector3 GetExitPosition()
    {
        Vector3 side = Vector3.ProjectOnPlane(_vehicle.Body.right, Vector3.up).normalized;

        return _vehicle.Body.position + side * _interactionDistance;
    }

    private void SetInteractionZone(bool isInZone)
    {
        if (_isInZone == isInZone)
            return;

        _isInZone = isInZone;
        _interactionZone.SetZoneState(isInZone);
    }

    private void PlayInteractionSound()
    {
        RuntimeManager.PlayOneShot(_interactionEvent, _vehicle.Body.position);
    }
}