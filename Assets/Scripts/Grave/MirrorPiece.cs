using UnityEngine;

// A mirror on a stand in a MirrorRoom. It sits on one cell; the player pushes it to the next
// cell or turns it. "Slash" = the glass runs like '/' seen from above (+X+Z diagonal), otherwise
// like '\'. Only the child "pane" turns; the stand and its box collider stay square to the grid.
public class MirrorPiece : MonoBehaviour
{
    [SerializeField] private Transform pane;
    [SerializeField] private bool slash = true;
    [Tooltip("Where this mirror stands in a solution (as built).")]
    [SerializeField] private bool hasSolvedCell;
    [SerializeField] private Vector2Int solvedCell;
    [Tooltip("Its cell at every push of the room's shortest solution (first = as built, last = solved). " +
             "Made by the menu \"NaWaBa/거울 동굴 난이도 계산 (Stage_Mirror)\"; easier difficulties start part-way.")]
    [SerializeField] private Vector2Int[] solutionPath = new Vector2Int[0];
    [SerializeField, Min(0.05f)] private float moveTime = 0.25f;
    [SerializeField, Min(30f)] private float turnSpeed = 480f;   // degrees per second

    private MirrorRoom room;
    private Vector2Int startCell;
    private bool startSlash;
    private Vector3 goal;   // local position in the room

    public Vector2Int Cell { get; private set; }
    public bool Slash => slash;
    public bool HasSolvedCell => hasSolvedCell;
    public Vector2Int SolvedCell => solvedCell;
    public int PathLength => solutionPath != null ? solutionPath.Length : 0;
    public Vector2Int PathCell(int i) => solutionPath[i];

    public void SetSolutionPath(Vector2Int[] cells) => solutionPath = cells ?? new Vector2Int[0];
    public bool Frozen { get; set; }
    public bool Moving => room != null && (RoomLocal - goal).sqrMagnitude > 0.0004f;
    public MirrorRoom Room => room;

    private Vector3 RoomLocal => room.transform.InverseTransformPoint(transform.position);
    private Quaternion PaneTurn => Quaternion.Euler(0f, slash ? -45f : 45f, 0f);

    public void Configure(Transform glass, bool startAsSlash, bool solvedKnown, Vector2Int solved)
    {
        pane = glass;
        slash = startAsSlash;
        hasSolvedCell = solvedKnown;
        solvedCell = solved;
        if (pane != null) pane.localRotation = PaneTurn;
    }

    // The shared glass is clear polished metal: in the cave it showed the blue sky. Here the pane
    // is a plain silver sheet lit by the cave's own lights (the city scenes keep the shared look).
    private void PaintGlass()
    {
        if (pane == null) return;
        var block = new MaterialPropertyBlock();
        foreach (Renderer face in pane.GetComponentsInChildren<Renderer>(true))
        {
            if (!face.name.StartsWith("Glass")) continue;
            face.GetPropertyBlock(block);
            block.SetColor("_BaseColor", GlassColor);
            block.SetColor("_Color", GlassColor);
            block.SetFloat("_Metallic", 0f);
            block.SetFloat("_Smoothness", 0.3f);
            face.SetPropertyBlock(block);
        }
    }

    private static readonly Color GlassColor = new Color(0.72f, 0.76f, 0.8f, 0.9f);

    private void Awake() => PaintGlass();

    public void Bind(MirrorRoom owner, Vector2Int at)
    {
        room = owner;
        startCell = at;
        startSlash = slash;
        MoveTo(at, true);
        SetSlash(slash, true);
    }

    // A new start cell for this run (difficulty); the reset plate returns here.
    public void Restart(Vector2Int at)
    {
        startCell = at;
        MoveTo(at, true);
    }

    public void MoveTo(Vector2Int at, bool instant)
    {
        Cell = at;
        Vector3 c = room.Center(at);
        goal = new Vector3(c.x, RoomLocal.y, c.z);
        if (instant) transform.position = room.transform.TransformPoint(goal);
    }

    public void Turn() => SetSlash(!slash, false);

    public void SetSlash(bool value, bool instant)
    {
        slash = value;
        if (instant && pane != null) pane.localRotation = PaneTurn;
    }

    public bool ResetToStart()
    {
        bool changed = Cell != startCell || slash != startSlash;
        MoveTo(startCell, false);
        SetSlash(startSlash, false);
        return changed;
    }

    private void Update()
    {
        if (room == null || Frozen) return;
        float speed = room.Cell / moveTime;
        Vector3 now = RoomLocal;
        if ((now - goal).sqrMagnitude > 0.000001f)
            transform.position = room.transform.TransformPoint(Vector3.MoveTowards(now, goal, speed * Time.deltaTime));
        if (pane != null)
            pane.localRotation = Quaternion.RotateTowards(pane.localRotation, PaneTurn, turnSpeed * Time.deltaTime);
    }
}
