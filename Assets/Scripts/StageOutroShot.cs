using System;
using UnityEngine;
using UnityEngine.InputSystem;

// A short scripted camera shot: glide from where the camera is to a viewpoint looking at
// something (what comes next: the closed stone door, the opened door …), hold, then either glide
// back into the follow camera or stay (the scene is about to change).
// The stage controller adds it to the follow camera with For() and calls Play().
public class StageOutroShot : MonoBehaviour
{
    private ClimbCameraController follow;
    private Action finished;
    private Vector3 fromPosition, eye, lookAt;
    private Quaternion fromRotation;
    private float moveTime, holdTime, elapsed;
    private bool returnToFollow, allowSkip;
    private const float BlendBack = 0.7f;

    public bool IsPlaying { get; private set; }

    public static StageOutroShot For(ClimbCameraController followCamera)
    {
        if (followCamera == null) return null;
        StageOutroShot shot = followCamera.GetComponent<StageOutroShot>();
        return shot != null ? shot : followCamera.gameObject.AddComponent<StageOutroShot>();
    }

    public void Play(Vector3 viewFrom, Vector3 viewAt, float glide, float hold, ClimbCameraController followCamera,
        bool backToFollow, bool skippable, Action onFinished)
    {
        follow = followCamera;
        finished = onFinished;
        eye = viewFrom;
        lookAt = viewAt;
        moveTime = Mathf.Max(0.05f, glide);
        holdTime = Mathf.Max(0f, hold);
        returnToFollow = backToFollow;
        allowSkip = skippable;
        fromPosition = transform.position;
        fromRotation = transform.rotation;
        elapsed = 0f;
        IsPlaying = true;
        if (follow != null) follow.enabled = false;
    }

    public void Stop()
    {
        if (!IsPlaying) return;
        IsPlaying = false;
        if (follow != null && returnToFollow) follow.enabled = true;
        Action callback = finished;
        finished = null;
        callback?.Invoke();
    }

    private void LateUpdate()
    {
        if (!IsPlaying) return;
        elapsed += Time.deltaTime;
        if (allowSkip && elapsed > 0.3f && SkipPressed()) { Stop(); return; }

        Quaternion view = Quaternion.LookRotation(lookAt - eye, Vector3.up);
        if (elapsed < moveTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, elapsed / moveTime);
            transform.SetPositionAndRotation(Vector3.Lerp(fromPosition, eye, k), Quaternion.Slerp(fromRotation, view, k));
            return;
        }
        float held = elapsed - moveTime;
        if (held < holdTime || !returnToFollow)
        {
            transform.SetPositionAndRotation(eye, view);
            if (held >= holdTime && !returnToFollow) Stop();
            return;
        }
        float b = (held - holdTime) / BlendBack;
        if (follow != null)
        {
            follow.GetFollowPose(out Vector3 p, out Quaternion r);
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(b));
            transform.SetPositionAndRotation(Vector3.Lerp(eye, p, k), Quaternion.Slerp(view, r, k));
        }
        if (b >= 1f) Stop();
    }

    private void OnDisable()
    {
        if (IsPlaying) Stop();
    }

    private static bool SkipPressed()
    {
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame);
    }
}
