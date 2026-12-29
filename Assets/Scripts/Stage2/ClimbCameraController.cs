using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

public class ClimbCameraController : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private InputRouter inputRouter;
    [SerializeField] private LayerMask obstacleMask;
    [Tooltip("Radius of the ball that keeps the camera off obstacles (m). The keep uses a wider one so " +
             "the lens stays clear of the dressed wall faces, which have no colliders.")]
    [SerializeField] private float collisionRadius = 0.2f;
    private static readonly RaycastHit[] obstacleHits = new RaycastHit[16];

    [SerializeField] private float targetHeight = 1f;
    [SerializeField] private float distance = 5f;
    [SerializeField] private float sensitivity = 0.15f;
    [SerializeField] private float pitch = 20f;

    // 원격 조작자가 Q/E로 카메라를 돌리는 속도(도/초)
    [SerializeField] private float remoteLookSpeed = 120f;
    [Tooltip("Lobby: never lock the mouse; turn with the right mouse button held, or Q / E.")]
    [SerializeField] private bool freeCursor;
    public bool FreeCursor => freeCursor;
    [SerializeField] private float keyTurnSpeed = 110f;
    // 원격 조작자가 R/F로 카메라를 위아래로 기울이는 속도(도/초)
    [SerializeField] private float remotePitchSpeed = 70f;

    [SerializeField] private float minPitch = -20f;
    private float MinPitch => minPitch;
    private const float MaxPitch = 65f;
    private float defaultPitch;

    private float yaw;
    internal bool GravityCamera { get; set; }
    // 0 = pulled in front of obstacles as everywhere, 1 = at its full distance through them.
    internal float OpenView { get; set; }
    internal Vector3 FollowPivot => target.position + Vector3.up * targetHeight;

    // The camera's turn: a game player's PC sends its own, the host shows the same direction (so the
    // web guests' picture and the host's camera-relative steering match the runner).
    public float Yaw
    {
        get => yaw;
        set => yaw = value;
    }

    // A stage may change the view for one part (the elevator's cabinet floor looks down from higher).
    public float Distance
    {
        get => distance;
        set => distance = Mathf.Max(0.5f, value);
    }

    public float Pitch
    {
        get => pitch;
        set => pitch = Mathf.Clamp(value, MinPitch, MaxPitch);
    }

    // The tilt ResetBehindTarget goes back to.
    public float DefaultPitch
    {
        get => defaultPitch;
        set => defaultPitch = Mathf.Clamp(value, MinPitch, MaxPitch);
    }

    // A game player's PC follows the runner's character drawn there (RunnerView) instead.
    public void SetTarget(Transform newTarget)
    {
        if (newTarget != null) target = newTarget;
    }

    // 이동 방향에는 카메라의 수평 회전만 사용합니다.
    public Quaternion PlanarRotation =>
        Quaternion.Euler(0f, yaw, 0f);

    private void Awake()
    {
        if (target == null || inputRouter == null)
        {
            Debug.LogError(
                "ClimbCameraController: Target과 InputRouter를 연결하세요.",
                this);
            enabled = false;
            return;
        }

        yaw = target.eulerAngles.y;
        pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
        defaultPitch = pitch;
    }

    private void Update()
    {
        // Result screen: the mouse is for its buttons (a click must not lock the cursor).
        if (!inputRouter.isActiveAndEnabled || StageSceneLoader.ResultShowing || NaWaBaSettings.IsOpen)
        {
            ReleaseCursor();
            return;
        }

        // 원격 조작 중: 호스트 마우스는 풀어 두고, 웹의 Q/E 입력으로만 회전합니다.
        // 호스트 창이 포커스를 잃어도 원격 회전은 계속 적용됩니다.
        if (inputRouter.IsRemoteControl)
        {
            ReleaseCursor();
            yaw = Mathf.Repeat(
                yaw + inputRouter.ReadLook() * remoteLookSpeed * Time.deltaTime,
                360f);
            // R = 위로 올려다보기(카메라가 내려감), F = 내려다보기
            pitch = Mathf.Clamp(
                pitch - inputRouter.ReadLookY() * remotePitchSpeed * Time.deltaTime,
                MinPitch, MaxPitch);
            return;
        }

        if (freeCursor)
        {
            if (Cursor.lockState != CursorLockMode.None) ReleaseCursor();
            Mouse freeMouse = Mouse.current;
            if (Application.isFocused && freeMouse != null && freeMouse.rightButton.isPressed)
            {
                Vector2 d = freeMouse.delta.ReadValue();
                yaw = Mathf.Repeat(yaw + d.x * sensitivity, 360f);
                pitch = Mathf.Clamp(pitch - d.y * sensitivity, MinPitch, MaxPitch);
            }
            Keyboard keys = Keyboard.current;
            if (Application.isFocused && keys != null)
            {
                float turn = (keys.eKey.isPressed ? 1f : 0f) - (keys.qKey.isPressed ? 1f : 0f);
                yaw = Mathf.Repeat(yaw + turn * keyTurnSpeed * Time.deltaTime, 360f);
            }
            return;
        }

        if (!Application.isFocused)
        {
            ReleaseCursor();
            return;
        }

        if (Keyboard.current != null &&
            Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            ReleaseCursor();
            return;
        }

        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        if (Cursor.lockState != CursorLockMode.Locked)
        {
            bool overUI = (EventSystem.current != null &&
                           EventSystem.current.IsPointerOverGameObject()) ||
                          NaWaBaSettings.BlocksPointer(mouse.position.ReadValue());

        // UI 이외의 게임 화면을 클릭하면 조작을 시작합니다.
            if (mouse.leftButton.wasPressedThisFrame && !overUI)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            return;
        }

        Vector2 delta = mouse.delta.ReadValue();

        yaw = Mathf.Repeat(yaw + delta.x * sensitivity, 360f);
        pitch = Mathf.Clamp(
            pitch - delta.y * sensitivity, MinPitch, MaxPitch);
    }

    private void LateUpdate()
    {
        if (target == null) return;
        GetFollowPose(out Vector3 position, out Quaternion rotation);
        transform.SetPositionAndRotation(position, rotation);
    }

    // Behind the player, facing where the player faces, at the default tilt
    // (used at stage start and after the intro camera).
    public void ResetBehindTarget()
    {
        if (target == null) return;
        yaw = target.eulerAngles.y;
        pitch = defaultPitch;
        ViewReset?.Invoke(this);
    }

    // The host's stage turned its camera back behind the player: a game player who is the runner
    // looks through their own camera, so it is told to them (GameHostTurns -> LookAlong).
    public static event System.Action<ClimbCameraController> ViewReset;

    public void LookAlong(float direction)
    {
        yaw = Mathf.Repeat(direction, 360f);
        pitch = defaultPitch;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => ViewReset = null;

    // Where the follow camera wants to be this frame (the intro camera ends here).
    public void GetFollowPose(out Vector3 position, out Quaternion cameraRotation)
    {
        Vector3 pivot = FollowPivot;
        NormalFollowPose(pivot, out position, out cameraRotation);
        if (OpenView <= 0f) return;

        // Inside a gravity room nothing pulls the camera in (GravitySeeThrough makes what is in the
        // way see-through); it only stays above the runner's feet.
        Quaternion open = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 back = open * Vector3.back;
        float range = distance;
        if (back.y < 0f) range = Mathf.Min(range, Mathf.Max(0.5f, (targetHeight - 0.3f) / -back.y));
        float weight = Mathf.SmoothStep(0f, 1f, OpenView);
        position = Vector3.Lerp(position, pivot + back * range, weight);
        cameraRotation = Quaternion.Slerp(cameraRotation, open, weight);
    }

    private void NormalFollowPose(Vector3 pivot, out Vector3 position, out Quaternion cameraRotation)
    {
        FollowPoseAt(pivot, Quaternion.Euler(pitch, yaw, 0f), distance, out position, out cameraRotation);
        if (!GravityCamera) return;

        // Close to a hatch, look down over the runner instead of through their head.
        // Test the raised ray against the same walls.
        float clearance = Vector3.Distance(pivot, position);
        if (clearance >= 2.4f) return;
        float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.4f, 0.8f, clearance));
        float tilt = Mathf.Lerp(pitch, 76f, blend);
        FollowPoseAt(pivot, Quaternion.Euler(tilt, yaw, 0f), Mathf.Min(distance, 3f), out Vector3 raised, out Quaternion view);
        if ((raised - pivot).sqrMagnitude > clearance * clearance)
        {
            position = raised;
            cameraRotation = view;
        }
    }

    // "position" pulled in to where nothing solid is between it and the pivot.
    internal Vector3 ClearOfWalls(Vector3 pivot, Vector3 position)
    {
        Vector3 way = pivot - position;
        if (way.sqrMagnitude < 0.0001f) return position;
        FollowPoseAt(pivot, Quaternion.LookRotation(way), way.magnitude, out Vector3 clear, out _);
        return clear;
    }

    private void FollowPoseAt(Vector3 pivot, Quaternion rotation, float range, out Vector3 position, out Quaternion cameraRotation)
    {
        Vector3 backward = rotation * Vector3.back;

        float actualDistance = range;

        // The followed character's own colliders never pull the camera in (the keep's mask also
        // takes the Default layer, where its walls and the player are). Hits the ball already
        // overlaps at the start report distance 0 and are skipped, as Physics.SphereCast does.
        int count = Physics.SphereCastNonAlloc(pivot, collisionRadius, backward, obstacleHits, range,
            obstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = obstacleHits[i];
            if (hit.distance <= 0f) continue;
            Transform other = hit.collider.transform;
            if (other == target || other.IsChildOf(target) || target.IsChildOf(other)) continue;
            actualDistance = Mathf.Min(actualDistance, Mathf.Max(0.05f, hit.distance - 0.05f));
        }

        position = pivot + backward * actualDistance;
        cameraRotation = rotation;
    }

    private void ReleaseCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
            ReleaseCursor();
    }

    private void OnDisable()
    {
        ReleaseCursor();
    }
}
