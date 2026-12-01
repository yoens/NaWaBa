using UnityEngine;

// One place showing an entered picture (over the exit of the shadow room, on the final altar).
// It holds one hidden picture per possible symbol (ids) and shows the entered one.
public class VaultSlot : MonoBehaviour
{
    [SerializeField] private int[] ids = new int[0];
    [SerializeField] private GameObject[] pictures = new GameObject[0];

    public int ShownSymbol
    {
        get
        {
            for (int i = 0; i < pictures.Length && i < ids.Length; i++)
                if (pictures[i] != null && pictures[i].activeSelf) return ids[i];
            return -1;
        }
    }

    public void Configure(int[] symbolIds, GameObject[] symbolPictures)
    {
        ids = symbolIds;
        pictures = symbolPictures;
    }

    private void Awake() => Show(-1);

    public void Show(int id)
    {
        for (int i = 0; i < pictures.Length; i++)
            if (pictures[i] != null) pictures[i].SetActive(i < ids.Length && ids[i] == id);
    }
}
