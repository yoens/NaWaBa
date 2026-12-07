using UnityEngine;

// The character this PC shows playing: the stage's player on the host (also while a web guest or
// a game player plays it), the runner drawn from the host's samples on a game player's PC while
// watching, or the PC's own character while it is the runner. City stage looks (mirrors, street
// fog, the carried power core) follow it, so they look the same on every PC.
public static class ShownCharacter
{
    private static ClimbActorController actor;
    private static int actorScene = -1;

    public static Transform Current
    {
        get
        {
            if (GameSession.IsGamePlayer)
            {
                RunnerView view = RunnerView.Instance;
                if (view != null && !view.Hidden && view.Avatar != null) return view.Avatar;
            }
            ClimbActorController a = Actor;
            return a != null ? a.transform : null;
        }
    }

    public static Animator CurrentAnimator
    {
        get
        {
            Transform t = Current;
            return t != null ? t.GetComponentInChildren<Animator>() : null;
        }
    }

    private static ClimbActorController Actor
    {
        get
        {
            int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            if (actor == null || actorScene != scene)
            {
                actor = Object.FindFirstObjectByType<ClimbActorController>(FindObjectsInactive.Include);
                actorScene = scene;
            }
            return actor;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        actor = null;
        actorScene = -1;
    }
}
