using System.Collections.Generic;
using UnityEngine;

public static class GridLogic
{
    // Направления: 0 — вверх, 1 — вправо,
    // 2 — вниз, 3 — влево.
    // Начало координат — верхний левый угол.
    private static readonly Vector2Int[] Directions =
    {
        new Vector2Int(0, -1),
        new Vector2Int(1, 0),
        new Vector2Int(0, 1),
        new Vector2Int(-1, 0)
    };


    // ВРАЩЕНИЕ
    public static (bool up, bool right, bool down, bool left) Rotate(
        bool up,
        bool right,
        bool down,
        bool left,
        int steps)
    {
        steps = ((steps % 4) + 4) % 4;

        for (int i = 0; i < steps; i++)
        {
            bool temp = up;

            up = left;
            left = down;
            down = right;
            right = temp;
        }

        return (up, right, down, left);
    }


    // ПОЛУЧЕНИЕ ДОСТИЖИМЫХ КЛЕТОК (BFS)
    public static bool[,] GetConnectedCells(
        (bool up, bool right, bool down, bool left)[,] roads,
        Vector2Int start)
    {
        int width = roads.GetLength(0);
        int height = roads.GetLength(1);

        bool[,] connected = new bool[width, height];

        // Проверяем корректность стартовых координат.
        if (!IsInside(start, width, height))
            return connected;

        // Если START не имеет дорог, питание не распространяется.
        if (!HasAnyRoad(roads[start.x, start.y]))
            return connected;

        Queue<Vector2Int> queue = new Queue<Vector2Int>();

        connected[start.x, start.y] = true;
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            Vector2Int current = queue.Dequeue();

            for (int direction = 0; direction < 4; direction++)
            {
                Vector2Int next = current + Directions[direction];

                // Проверяем границы поля.
                if (!IsInside(next, width, height))
                    continue;

                // Уже получившая питание клетка.
                if (connected[next.x, next.y])
                    continue;

                // Проверяем соединение с обеих сторон.
                if (!HasRoad(roads[current.x, current.y], direction))
                    continue;

                if (!HasRoad(roads[next.x, next.y], GetOpposite(direction)))
                    continue;

                // Передаём питание соседней клетке.
                connected[next.x, next.y] = true;
                queue.Enqueue(next);
            }
        }

        return connected;
    }



    // ПРОВЕРКА ПУТИ ОТ START ДО END
    public static bool Validate(
        (bool up, bool right, bool down, bool left)[,] roads,
        Vector2Int start,
        Vector2Int end)
    {
        int width = roads.GetLength(0);
        int height = roads.GetLength(1);

        // START и END должны находиться внутри поля.
        if (!IsInside(start, width, height) ||
            !IsInside(end, width, height))
            return false;

        // START должен иметь хотя бы одну дорогу.
        if (!HasAnyRoad(roads[start.x, start.y]))
            return false;

        // Получаем все клетки, достижимые от START.
        bool[,] connected = GetConnectedCells(roads, start);

        // Проверяем только достижимость END.
        return connected[end.x, end.y];
    }



    // ВСПОМОГАТЕЛЬНЫЕ МЕТОДЫ

    private static bool IsInside(Vector2Int position, int width, int height)
    {
        return position.x >= 0 &&
               position.y >= 0 &&
               position.x < width &&
               position.y < height;
    }

    private static bool HasAnyRoad(
        (bool up, bool right, bool down, bool left) cell)
    {
        return cell.up || cell.right || cell.down || cell.left;
    }

    private static bool HasRoad(
        (bool up, bool right, bool down, bool left) cell,
        int direction)
    {
        switch (direction)
        {
            case 0: return cell.up;
            case 1: return cell.right;
            case 2: return cell.down;
            case 3: return cell.left;
            default: return false;
        }
    }

    private static int GetOpposite(int direction)
    {
        return (direction + 2) % 4;
    }
}