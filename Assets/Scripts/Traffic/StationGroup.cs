using System.Collections.Generic;

// ПЗ 6–7, задание 2: группа из 1–3 человек, которые вместе переходят между точками интереса на платформе.
public class StationGroup
{
    public readonly List<StationPerson> members = new List<StationPerson>();
    public PlatformPoint point;     // где стоят сейчас (или куда идут)
    public float timer;             // сколько ещё стоять, с
    public bool leave;              // уйти от очереди к точкам интереса (поезд ушёл или не успели)
}
