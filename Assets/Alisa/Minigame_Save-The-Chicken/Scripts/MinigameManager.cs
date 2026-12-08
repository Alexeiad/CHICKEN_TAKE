using System.Collections;
using System.Collections.Generic;
using UnityEditorInternal.Profiling.Memory.Experimental;
using UnityEngine;

public class MinigameManager : MonoBehaviour
{
    public int cellsCount = 64;

    public MinigameCell cellPrefab;

    public GameObject gridField;

    private List<MinigameCell> minigameCells = new List<MinigameCell>();

    private void Awake()
    {
        SpawnCells();
    }

    private void SpawnCells()
    {
        if (cellPrefab != null)
        {
            for (int i = 0; i < cellsCount; i++)
            {
                MinigameCell spawnedCell = Instantiate(cellPrefab, Vector3.zero, Quaternion.identity, gridField.transform);

                minigameCells.Add(spawnedCell);

                Debug.Log($"Создана ячейка поля с индексом: {spawnedCell.Index}");
            }
        }
    }
}
