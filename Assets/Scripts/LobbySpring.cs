using UnityEngine;

// A spring / trampoline on the lobby ship: whoever lands in its trigger is thrown up by "height"
// metres (out of the cargo hatch). The model squashes (a spring) or sags (a trampoline mat,
// "sag" > 0) and comes back each time.
[RequireComponent(typeof(Collider))]
public class LobbySpring : MonoBehaviour
{
    [SerializeField, Min(0.5f)] private float height = 6.5f;
    [SerializeField] private Transform model;
    [SerializeField, Min(0.05f)] private float cooldown = 0.4f;
    [Tooltip("Trampoline: how far the mat dips (0 = squash the model like a spring).")]
    [SerializeField, Min(0f)] private float sag;

    private Vector3 modelScale, modelHome;
    private float squash, readyAt;

    public void Configure(float launchHeight, Transform springModel, float matSag = 0f)
    {
        height = launchHeight;
        model = springModel;
        sag = matSag;
    }

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        if (model != null)
        {
            modelScale = model.localScale;
            modelHome = model.localPosition;
        }
    }

    private void OnTriggerStay(Collider other)
    {
        if (Time.time < readyAt) return;
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor == null || !actor.IsGrounded) return;
        actor.Launch(height);
        readyAt = Time.time + cooldown;
        squash = 1f;
        NaWaBaAudio.Play(NaWaBaSfx.Jump, 1f, 0.7f);
        NaWaBaAudio.Play(NaWaBaSfx.Button, 0.8f, 1.3f);
    }

    private void Update()
    {
        if (model == null || squash <= 0f) return;
        squash = Mathf.Max(0f, squash - Time.deltaTime * 3f);
        // Down and back up, a little less each time (about a third of a second).
        float t = 1f - squash;
        float wave = Mathf.Sin(t * Mathf.PI * 2f) * squash;
        if (sag > 0f)
        {
            model.localPosition = modelHome + Vector3.down * (sag * wave);
            return;
        }
        float y = 1f - 0.4f * wave;
        model.localScale = new Vector3(modelScale.x * (2f - y), modelScale.y * y, modelScale.z * (2f - y));
    }
}
