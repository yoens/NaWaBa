using UnityEngine;

// The handle that gives a vault room's answer. Standing next to it (its trigger) and jumping
// pulls it: the handle swings down and back up, and the stage judges the room's seal.
[RequireComponent(typeof(Collider))]
public class VaultLever : MonoBehaviour
{
    [SerializeField] private VaultPuzzle puzzle;
    [SerializeField] private Transform handle;      // turned around its local X
    [SerializeField] private float upAngle = -40f, downAngle = 45f;
    [SerializeField, Min(0.1f)] private float pullTime = 0.6f;

    private VaultStageController stage;
    private float t = -1f;

    public VaultPuzzle Puzzle => puzzle;

    public void Configure(VaultPuzzle target, Transform handlePart)
    {
        puzzle = target;
        handle = handlePart;
    }

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        stage = FindFirstObjectByType<VaultStageController>();
        Apply(0f);
    }

    public void Pull()
    {
        t = 0f;
        NaWaBaAudio.PlayAt(NaWaBaSfx.Lever, transform.position);
    }

    private void Update()
    {
        if (t < 0f) return;
        t += Time.deltaTime;
        float u = Mathf.Clamp01(t / pullTime);
        Apply(Mathf.Sin(u * Mathf.PI));   // down and back up
        if (u >= 1f) t = -1f;
    }

    private void Apply(float k)
    {
        if (handle != null) handle.localRotation = Quaternion.Euler(Mathf.Lerp(upAngle, downAngle, k), 0f, 0f);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        if (stage != null && other.GetComponentInParent<ClimbActorController>() != null) stage.SetLever(this);
    }

    private void OnTriggerExit(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        if (stage != null && other.GetComponentInParent<ClimbActorController>() != null) stage.ClearLever(this);
    }
}
