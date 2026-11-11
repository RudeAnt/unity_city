using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// ПЗ 3: изменение масштаба объекта, как в методичке (localScale += Vector3).
// Задание 2: отдельные клавиши для каждой оси:
// U/J — ось x, I/K — ось y, O/L — ось z (первая клавиша увеличивает, вторая уменьшает).
public class Scale : MonoBehaviour
{
    // Шаг изменения масштаба за один кадр
    public float step = 0.02f;
    // Меньше этого размера объект не сжимается
    public float minScale = 0.1f;

    // Start is called before the first frame update
    void Start()
    {
    }

    // Update is called once per frame
    void Update()
    {
        Transform t = GetComponent<Transform>();

        if (Input.GetKey(KeyCode.U)) t.localScale += new Vector3(step, 0f, 0f);
        if (Input.GetKey(KeyCode.J)) t.localScale += new Vector3(-step, 0f, 0f);
        if (Input.GetKey(KeyCode.I)) t.localScale += new Vector3(0f, step, 0f);
        if (Input.GetKey(KeyCode.K)) t.localScale += new Vector3(0f, -step, 0f);
        if (Input.GetKey(KeyCode.O)) t.localScale += new Vector3(0f, 0f, step);
        if (Input.GetKey(KeyCode.L)) t.localScale += new Vector3(0f, 0f, -step);

        // Не даём масштабу стать нулевым или отрицательным
        Vector3 s = t.localScale;
        s.x = Mathf.Max(s.x, minScale);
        s.y = Mathf.Max(s.y, minScale);
        s.z = Mathf.Max(s.z, minScale);
        t.localScale = s;
    }
}
