using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// ПЗ 3: перемещение объекта по клавишам, как в методичке:
// берём компонент Transform и прибавляем к position вектор смещения.
// Стрелки и WASD — по горизонтали, Q/E — вниз/вверх (задание 1 для самостоятельной работы).
public class Move : MonoBehaviour
{
    // Шаг смещения за один кадр (в методичке 0.1f)
    public float step = 0.1f;

    // Start is called before the first frame update
    void Start()
    {
    }

    // Update is called once per frame
    void Update()
    {
        Transform t = GetComponent<Transform>();

        if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D))
            t.position = t.position + new Vector3(step, 0f, 0f);
        if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A))
            t.position = t.position + new Vector3(-step, 0f, 0f);
        if (Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W))
            t.position = t.position + new Vector3(0f, 0f, step);
        if (Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S))
            t.position = t.position + new Vector3(0f, 0f, -step);

        // Вертикаль (зелёная ось y)
        if (Input.GetKey(KeyCode.E))
            t.position += new Vector3(0f, step, 0f);
        if (Input.GetKey(KeyCode.Q))
            t.position += new Vector3(0f, -step, 0f);
    }
}
