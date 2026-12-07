using UnityEngine;

// 도시 1 반복되는 거리: walking legs for a CityWalker from how fast it really moves, so the host and
// game players' PCs (where WorldSync moves it and CityWalker is off) animate it the same way.
public class CityWalkerGait : MonoBehaviour
{
    private ClimbCharacterAnimator driver;
    private Vector3 last;
    private float speed;
    private bool started;

    private void Start()
    {
        driver = GetComponentInChildren<ClimbCharacterAnimator>(true);
        if (driver != null) driver.ExternallyDriven = true;
        last = transform.position;
        started = true;
    }

    private void LateUpdate()
    {
        if (!started || driver == null) return;
        float dt = Time.deltaTime;
        Vector3 now = transform.position;
        Vector3 moved = now - last;
        last = now;
        moved.y = 0f;
        // A jump of metres in one frame is a hide / appear, not walking.
        float measured = dt > 0f && moved.sqrMagnitude < 4f ? moved.magnitude / dt : 0f;
        speed = Mathf.Lerp(speed, measured, 1f - Mathf.Exp(-10f * dt));
        driver.Drive(speed < 0.05f ? 0f : speed, true, 0f);
    }
}
