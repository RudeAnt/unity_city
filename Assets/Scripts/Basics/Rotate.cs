using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// ПЗ 3: вращение объекта, как в методичке: углы хранятся в переменных x, y, z,
// новое положение задаётся через Quaternion.Euler(x, y, z).
// Клавиши X, Y, Z увеличивают угол вокруг своей оси; с зажатым Shift — уменьшают.
public class Rotate : MonoBehaviour
{
    // На сколько градусов меняется угол за один кадр
    public float step = 1f;

    float x = 0, y = 0, z = 0;

    // Start is called before the first frame update
    void Start()
    {
        // Начинаем с текущего поворота объекта, чтобы он не «прыгал» при запуске
        Vector3 angles = GetComponent<Transform>().rotation.eulerAngles;
        x = angles.x;
        y = angles.y;
        z = angles.z;
    }

    // Update is called once per frame
    void Update()
    {
        Transform t = GetComponent<Transform>();

        float direction = 1f;
        if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) direction = -1f;

        if (Input.GetKey(KeyCode.X)) x = x + step * direction;
        if (Input.GetKey(KeyCode.Y)) y = y + step * direction;
        if (Input.GetKey(KeyCode.Z)) z = z + step * direction;

        t.rotation = Quaternion.Euler(x, y, z);
    }
}
