using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public class MG_Behaviour : MonoBehaviour
{
    [SerializeField] private GameObject _parentWithImages;  


    private List<MinigameCell> _cells;

    private void Start()
    {
        Execute();
    }
    public void Execute()
    {
        _cells = _parentWithImages.GetComponentsInChildren<MinigameCell>(true).ToList();

        _cells.ForEach(cell => cell.GetComponent<Image>().enabled=false);



    }
}
