using UnityEngine;

// One elevator car of the endless elevator (one stands at the entrance of every floor; riding
// = doors shut, the car hums and the floor sign changes, the player is moved to the next car).
// Look only, on every PC: the host's stage sets Open / Floor sign / Button / Riding; game players'
// PCs get them from CityElevatorVisualSync.
// 2026-12-07: while Riding the car judders, its light flickers and the floor sign flips through
// wrong floors (the real Sign is shown again when the ride ends).
public class CityElevatorCar : MonoBehaviour
{
    [SerializeField] private Transform doorLeft, doorRight;
    [SerializeField, Min(0.2f)] private float doorTravel = 0.8f;
    [Tooltip("Floor signs over the door (inside and out): one child per sign, only the current one shown.")]
    [SerializeField] private GameObject[] floorSigns = new GameObject[0];
    [SerializeField] private CityLamp nextButton;
    [SerializeField] private Transform inside;      // centre of the car floor (where riders stand)

    private Vector3 leftRest, rightRest, carRest;
    private Quaternion carRestRotation;
    private bool ready;
    private bool riding;
    private float scrambleLeft;
    private Light carLight;
    private float carLightFull;

    public float Open { get; set; } = 1f;     // 0 shut .. 1 open
    public int Sign { get; private set; } = -1;
    public bool ButtonLit => nextButton != null && nextButton.Lit;
    public Transform Inside => inside != null ? inside : transform;
    public Transform DoorLeft => doorLeft;
    public Transform DoorRight => doorRight;

    public bool Riding
    {
        get => riding;
        set
        {
            if (riding == value) return;
            Ready();
            riding = value;
            if (!riding)
            {
                transform.localPosition = carRest;
                transform.localRotation = carRestRotation;
                if (carLight != null) carLight.intensity = carLightFull;
                ShowSign(Sign);
            }
        }
    }

    private void Ready()
    {
        if (ready) return;
        ready = true;
        if (doorLeft != null) leftRest = doorLeft.localPosition;
        if (doorRight != null) rightRest = doorRight.localPosition;
        carRest = transform.localPosition;
        carRestRotation = transform.localRotation;
        carLight = GetComponentInChildren<Light>(true);
        if (carLight != null) carLightFull = carLight.intensity;
    }

    private void Awake() => Ready();

    public void ShowSign(int index)
    {
        Sign = index;
        ShowSignOnly(index);
    }

    private void ShowSignOnly(int index)
    {
        for (int i = 0; i < floorSigns.Length; i++)
            if (floorSigns[i] != null && floorSigns[i].activeSelf != (i == index)) floorSigns[i].SetActive(i == index);
    }

    public void SetButton(bool lit)
    {
        if (nextButton != null) nextButton.SetLit(lit);
    }

    private void LateUpdate()
    {
        Ready();
        float open = Mathf.Clamp01(Open);
        // Doors slide apart along the car's local X (they close from the sides to the middle).
        if (doorLeft != null) doorLeft.localPosition = leftRest + Vector3.left * (doorTravel * open);
        if (doorRight != null) doorRight.localPosition = rightRest + Vector3.right * (doorTravel * open);
        if (riding) Judder(Time.deltaTime);
    }

    private void Judder(float dt)
    {
        float t = Time.time;
        // A few centimetres up and down, a slight roll; a jolt now and then.
        float jolt = Mathf.Repeat(t * 0.9f, 1f) < 0.08f ? 0.025f : 0f;
        float y = Mathf.Sin(t * 37f) * 0.006f + Mathf.Sin(t * 13f) * 0.008f - jolt;
        float roll = Mathf.Sin(t * 9f) * 0.35f;
        transform.localPosition = carRest + Vector3.up * y;
        transform.localRotation = carRestRotation * Quaternion.Euler(0f, 0f, roll);
        if (carLight != null)
            carLight.intensity = carLightFull * (Mathf.PerlinNoise(t * 9f, 0.3f) < 0.3f ? 0.15f : 0.85f + 0.15f * Mathf.Sin(t * 50f));
        scrambleLeft -= dt;
        if (scrambleLeft > 0f || floorSigns.Length == 0) return;
        scrambleLeft = 0.12f + Random.value * 0.12f;
        ShowSignOnly(Random.Range(0, floorSigns.Length));
    }
}
