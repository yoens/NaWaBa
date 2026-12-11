using UnityEngine;

// Map of the castle interior (stage 4) as text: one string per row, north (far) row first.
// Edit it in the Inspector, then run "NaWaBa > 성 내부 만들기 (Stage_Keep)" to rebuild.
//   #  wall (towers appear on corners automatically)
//   .  floor
//   S  start (one)            E  exit / goal (one)
//   C  checkpoint             M  northwest cell of the five-by-five partitioned hall
//   A  swinging axe           W  saw sliding across
//   P  floor spikes           R  arrows from the wall
// Every row must have the same length, and the outer border should be walls.
[CreateAssetMenu(fileName = "KeepLayout", menuName = "NaWaBa/Keep Layout")]
public class KeepLayout : ScriptableObject
{
    [TextArea(8, 30)] public string map =
        "#################\n" +
        "#E.A..#....R....#\n" +
        "####..#A#######.#\n" +
        "#..W.##.#M....#.#\n" +
        "#P####..#.....#C#\n" +
        "#.R.C...#..W..#.#\n" +
        "#####A###.....#.#\n" +
        "#...#.W.P..W..#.#\n" +
        "#.#.######A####A#\n" +
        "#.#....P..C..#..#\n" +
        "#.##########P#.##\n" +
        "#...A..S.R...W..#\n" +
        "#################";

    [Tooltip("Size of one map cell in metres (corridor width). Castle pieces are scaled to it.")]
    [Min(3f)] public float cellSize = 5f;
    public Color floorColor = new Color(0.55f, 0.53f, 0.5f);
    public Color floorColorAlt = new Color(0.48f, 0.46f, 0.44f);
    public Color trapMarkColor = new Color(0.45f, 0.18f, 0.16f);

    public string[] Rows() => map.Replace("\r", "").Trim('\n').Split('\n');

    // Each mark closes the edge east or south of that cell; dots leave it open.
    public static System.Collections.Generic.IEnumerable<(Vector2Int a, Vector2Int b)> Partitions(string[] rows)
    {
        string[] east = { ".....", ".|...", ".|...", "|.||.", "|...." };
        string[] south = { ".-.--", "----.", "...-.", ".--..", "....." };
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < rows[y].Length; x++)
        {
            if (rows[y][x] != 'M') continue;
            for (int j = 0; j < 5; j++)
            for (int i = 0; i < 5; i++)
            {
                Vector2Int a = new(x + i, y + j);
                if (east[j][i] == '|') yield return (a, a + Vector2Int.right);
                if (south[j][i] == '-') yield return (a, a + Vector2Int.up);
            }
        }
    }
}
