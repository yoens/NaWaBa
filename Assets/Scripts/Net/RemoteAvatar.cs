using System.Collections.Generic;
using UnityEngine;

// Another PC's character drawn here (lobby members, the runner in a stage): the chosen character's
// model, following the received samples smoothly, animated with the sender's own animator values.
// No colliders: it never pushes anything.
public sealed class RemoteAvatar
{
    private static readonly int SpeedId = Animator.StringToHash("Speed");
    private static readonly int GroundedId = Animator.StringToHash("Grounded");
    private static readonly int VerticalSpeedId = Animator.StringToHash("VerticalSpeed");

    public GameObject Root { get; private set; }
    public string Nickname { get; private set; } = "";
    public GameAvatar Last { get; private set; }
    public float SeenAt { get; private set; }

    private ClimbCharacterAnimator driver;
    private string character;
    private Vector3 target;
    private float targetYaw;
    private readonly float followRate;

    // Carried on between samples (2026-12-18, guest play: the camera on the drawn runner shook as
    // it glided from one ~30 Hz step to the next): the speed measured on the sender's clock moves
    // the target on until the next sample, at most MaxAhead.
    private const float MaxAhead = 0.1f;
    private Vector3 velocity;
    private float sampleHostTime = -1f;

    public RemoteAvatar(float followRate = 14f) { this.followRate = followRate; }

    // hostTime: the sender's clock when the sample was taken (0 = unknown: no carrying on).
    public void Apply(GameAvatar sample, float now, float hostTime = 0f)
    {
        if (sample == null) return;
        bool rebuilt = Root == null || character != (sample.character ?? "");
        if (rebuilt) Build(sample);
        Vector3 position = sample.Position;
        float dt = hostTime - sampleHostTime;
        if (rebuilt || hostTime <= 0f || sampleHostTime <= 0f || dt <= 0.005f || dt > 0.5f ||
            Vector3.Distance(position, target) > 6f)
            velocity = Vector3.zero;
        else
        {
            Vector3 measured = (position - target) / dt;
            velocity = measured.sqrMagnitude > 40f * 40f ? Vector3.zero : Vector3.Lerp(velocity, measured, 0.75f);
        }
        sampleHostTime = hostTime;
        target = position;
        targetYaw = sample.rotY;
        Nickname = sample.nickname ?? "";
        Last = sample;
        SeenAt = now;
    }

    public void Follow(float dt)
    {
        if (Root == null) return;
        float k = 1f - Mathf.Exp(-followRate * dt);
        Transform t = Root.transform;
        Vector3 ahead = target + velocity * Mathf.Clamp(Time.unscaledTime - SeenAt, 0f, MaxAhead);
        // A respawn / teleport jumps; normal movement glides.
        Vector3 position = Vector3.Distance(t.position, ahead) > 6f ? ahead : Vector3.Lerp(t.position, ahead, k);
        Quaternion rotation = Quaternion.Slerp(t.rotation, Quaternion.Euler(0f, targetYaw, 0f), k);
        t.SetPositionAndRotation(position, rotation);
        if (driver != null && Last != null) driver.Drive(Last.speed, Last.grounded, Last.vy);
    }

    public void SetVisible(bool visible)
    {
        if (Root != null && Root.activeSelf != visible) Root.SetActive(visible);
    }

    public void Destroy()
    {
        if (Root != null) Object.Destroy(Root);
        Root = null;
    }

    private void Build(GameAvatar sample)
    {
        Destroy();
        character = sample.character ?? "";
        Root = new GameObject("Remote Character " + (sample.id ?? ""));
        Root.transform.SetPositionAndRotation(sample.Position, Quaternion.Euler(0f, sample.rotY, 0f));
        CharacterDefinition definition = GameCharacters.Find(character);
        if (definition == null || definition.VisualPrefab == null) return;
        GameObject visual = Object.Instantiate(definition.VisualPrefab, Root.transform, false);
        // The character prefabs keep an offset on their root (e.g. 0.14, 1, 0.49): the local character
        // (PlayerCharacterVisual) resets it, so must this one, or it floats 1 m up (user report).
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;
        foreach (Collider c in visual.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
        driver = visual.GetComponentInChildren<ClimbCharacterAnimator>(true);
        if (driver != null) driver.ExternallyDriven = true;
    }

    // This PC's own character as a sample: where its model stands and what its animator shows
    // (the animator's own values include its short grace on bumpy ground, so the pose matches).
    public static GameAvatar Sample(ClimbActorController actor, string id, string nickname)
    {
        if (actor == null) return null;
        Transform body = actor.transform;
        Animator animator = actor.GetComponentInChildren<Animator>();
        Vector3 p = body.position;
        // The model on the character (a game player's own pick while they play on the host).
        PlayerCharacterVisual visual = actor.GetComponentInChildren<PlayerCharacterVisual>(true);
        CharacterDefinition shown = visual != null && visual.Shown != null ? visual.Shown : GameSession.SelectedCharacter;
        var sample = new GameAvatar {
            id = id, nickname = nickname,
            character = shown != null ? shown.CharacterId : "",
            px = p.x, py = p.y, pz = p.z, rotY = body.eulerAngles.y, grounded = true
        };
        if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
        {
            sample.speed = animator.GetFloat(SpeedId);
            sample.grounded = animator.GetBool(GroundedId);
            sample.vy = animator.GetFloat(VerticalSpeedId);
        }
        return sample;
    }
}

// The characters a remote sample can name. Filled from the lobby's character list (everyone passes
// through the lobby before a stage), so stage scenes can show the runner's character too.
public static class GameCharacters
{
    private static readonly List<CharacterDefinition> known = new List<CharacterDefinition>();

    public static void Remember(IEnumerable<CharacterDefinition> characters)
    {
        if (characters == null) return;
        foreach (CharacterDefinition c in characters)
            if (c != null && !known.Contains(c)) known.Add(c);
    }

    // Exactly this id, or null.
    public static CharacterDefinition FindExact(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (CharacterDefinition c in known)
            if (c != null && c.CharacterId == id) return c;
        if (GameSession.SelectedCharacter != null && GameSession.SelectedCharacter.CharacterId == id)
            return GameSession.SelectedCharacter;
        return null;
    }

    public static CharacterDefinition Find(string id)
    {
        foreach (CharacterDefinition c in known)
            if (c != null && c.CharacterId == id) return c;
        if (GameSession.SelectedCharacter != null && GameSession.SelectedCharacter.CharacterId == id)
            return GameSession.SelectedCharacter;
        // Unknown id (another build): still show someone.
        foreach (CharacterDefinition c in known) if (c != null) return c;
        return GameSession.SelectedCharacter;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => known.Clear();
}
