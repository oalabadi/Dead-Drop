using TMPro;
using UnityEngine;

// "v0.1.4" at the bottom right of the main menu. The number is the game's version from
// Edit > Project Settings > Player > Version (Application.version), so change it there.
[RequireComponent(typeof(TextMeshProUGUI))]
public class VersionLabel : MonoBehaviour
{
    private void OnEnable() => GetComponent<TMP_Text>().text = "v" + Application.version;
}
