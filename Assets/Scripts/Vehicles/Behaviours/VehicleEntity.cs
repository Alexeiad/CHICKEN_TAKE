using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

public class VehicleEntity : MonoBehaviour, IEntity
{
    public Transform Transform => transform;

    private IEntityRegistry<IEntity> _registry;
    public string Name { get; set; }

    [Inject]
    private void Construct(IEntityRegistry<IEntity> registry)
    {
        _registry = registry;
    }

    private void Start()
    {
        _registry?.Register(this); // ������������ ������ � ������� ��� ������
    }

    private void OnDestroy()
    {
        _registry?.Unregister(this); // ������� �� ������� ��� �����������
    }
}
