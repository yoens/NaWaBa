using System.Collections.Generic;
using UnityEngine;

// Stage 3: near the colour buttons the follow camera steps back, so the buttons beside the one the
// player stands on are in the picture while the order is shown (4 m apart: at the usual 5 m the
// neighbours were cut off). Only the distance changes, on every PC. Added by GateStageController.
[DefaultExecutionOrder(50)]
public sealed class GateView : MonoBehaviour
{
    private const float WideDistance = 10f;
    private const float Near = 3.5f, Far = 7f;   // m from the nearest button: fully wide .. usual
    private const float Ease = 3f;

    private ClimbCameraController view;
    private readonly List<Transform> plates = new List<Transform>();
    private float usual;

    public static void Begin(ClimbCameraController camera, List<MemoryPlate> buttons)
    {
        if (camera == null || camera.GetComponent<GateView>() != null) return;
        GateView added = camera.gameObject.AddComponent<GateView>();
        added.view = camera;
        added.usual = camera.Distance;
        foreach (MemoryPlate button in buttons) added.plates.Add(button.transform);
    }

    private void Update()
    {
        float nearest = float.MaxValue;
        Vector3 at = view.FollowPivot;
        foreach (Transform plate in plates)
        {
            if (plate == null) continue;
            Vector3 d = plate.position - at;
            d.y = 0f;
            nearest = Mathf.Min(nearest, d.magnitude);
        }
        float wanted = Mathf.Lerp(Mathf.Max(usual, WideDistance), usual, Mathf.InverseLerp(Near, Far, nearest));
        view.Distance = Mathf.Lerp(view.Distance, wanted, 1f - Mathf.Exp(-Ease * Time.deltaTime));
    }
}
