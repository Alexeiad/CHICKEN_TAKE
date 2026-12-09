using System.Collections;

public interface IRotatable
{
    public enum CellDirection
    {
        vectorUp = 0, vectorRight = 1, vectorDown = 2, vectorLeft = 3
    }

    public IEnumerator RotateCell(float rotationTime, float rotationDegree);

    //void RotateCell();
}

//public interface IRotationRequirement
//{
//    bool CanBeRotated { get; }
//}