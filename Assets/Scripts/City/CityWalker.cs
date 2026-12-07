using System.Collections.Generic;
using UnityEngine;

// 도시 1 반복되는 거리: one person in the crowd at the crossroads (since 2026-12-07 all alike: the
// street none of them walks into is the way). Walks a list of points (local to its parent, the crowd root), may stop at each, and
// hides (scale 0, under the street) when it disappears into a doorway at the end of a street.
// Moved only by CityStreetsStageController on the host; game players' PCs get its pose from
// WorldSync (which switches this component off there) and CityWalkerGait animates the legs.
public class CityWalker : MonoBehaviour
{
    private struct Stop { public Vector3 at; public float pause; }

    private readonly List<Stop> path = new List<Stop>();
    private int next;
    private float pauseLeft, speed = 1.6f;
    private Vector3 shownScale = Vector3.one;
    private bool scaleKnown;

    public bool Visible { get; private set; } = true;
    public bool Busy => Visible && (next < path.Count || pauseLeft > 0f);
    public float HiddenFor { get; set; }   // the stage's timer while hidden

    private void Remember()
    {
        if (scaleKnown) return;
        scaleKnown = true;
        if (transform.localScale.sqrMagnitude > 0.0001f) shownScale = transform.localScale;
    }

    public void Hide(float seconds)
    {
        Remember();
        Visible = false;
        HiddenFor = seconds;
        path.Clear();
        next = 0;
        pauseLeft = 0f;
        Vector3 p = transform.localPosition;
        transform.localPosition = new Vector3(p.x, -30f, p.z);
        transform.localScale = Vector3.zero;
    }

    public void Appear(Vector3 at, Vector3 facing)
    {
        Remember();
        Visible = true;
        transform.localPosition = at;
        transform.localScale = shownScale;
        Face(facing);
        path.Clear();
        next = 0;
        pauseLeft = 0f;
    }

    // A new route from where it stands (the old one is dropped).
    public void Route(float walkSpeed)
    {
        path.Clear();
        next = 0;
        pauseLeft = 0f;
        speed = Mathf.Max(0.2f, walkSpeed);
    }

    public void Add(Vector3 at, float pause = 0f) => path.Add(new Stop { at = at, pause = pause });

    public void Step(float dt)
    {
        if (!Visible) return;
        if (pauseLeft > 0f)
        {
            pauseLeft -= dt;
            return;
        }
        float move = speed * dt;
        while (next < path.Count && move > 0f)
        {
            Vector3 p = transform.localPosition;
            Vector3 to = path[next].at - p;
            to.y = 0f;
            float d = to.magnitude;
            if (d <= move)
            {
                transform.localPosition = new Vector3(path[next].at.x, path[next].at.y, path[next].at.z);
                move -= d;
                pauseLeft = path[next].pause;
                next++;
                if (pauseLeft > 0f) return;
                continue;
            }
            transform.localPosition = p + to / d * move;
            Face(to);
            move = 0f;
        }
    }

    private void Face(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) return;
        Quaternion target = Quaternion.LookRotation(direction, Vector3.up);
        transform.localRotation = Quaternion.RotateTowards(transform.localRotation, target, 720f * Time.deltaTime + 0.01f);
    }
}
