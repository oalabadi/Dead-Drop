using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// One save slot bar on the CREATE page.
// Empty: "+ NEW SAVE" (click to make one). Filled: name (pencil to rename), day / money / time
// played, a folder icon (shows the file in Explorer) and a red trash can (delete, with a confirm).
// Click the bar itself to play that save.
public class SaveSlotRow : MonoBehaviour
{
    [SerializeField] private int slot;
    [SerializeField] private Button bar;
    [SerializeField] private GameObject filledContent;
    [SerializeField] private GameObject emptyContent;
    [SerializeField] private TMP_InputField nameField;
    [SerializeField] private TMP_Text info;
    [SerializeField] private Button renameButton;
    [SerializeField] private Button folderButton;
    [SerializeField] private Button deleteButton;

    public event Action<int> Picked;
    public event Action<int, string> DeleteAsked;

    private SaveSystem.SlotState state;
    private GameSave save;

    public int Slot => slot;

    private void Awake()
    {
        bar.onClick.AddListener(OnBar);
        renameButton.onClick.AddListener(StartRename);
        folderButton.onClick.AddListener(ShowFile);
        deleteButton.onClick.AddListener(() => DeleteAsked?.Invoke(slot, save != null ? save.name : "Slot " + (slot + 1)));
        nameField.onEndEdit.AddListener(FinishRename);
        nameField.interactable = false;
    }

    private void OnEnable() => Refresh();

    public void Refresh()
    {
        state = SaveSystem.Peek(slot, out save);
        bool filled = state != SaveSystem.SlotState.Empty;
        filledContent.SetActive(filled);
        emptyContent.SetActive(!filled);
        renameButton.gameObject.SetActive(state == SaveSystem.SlotState.Ok);

        if (state == SaveSystem.SlotState.Ok)
        {
            nameField.SetTextWithoutNotify(save.name);
            info.text = "DAY " + save.day + "    " + GameState.FormatMoney(save.money) + "    " + save.PlayTimeText + " played";
        }
        else if (state == SaveSystem.SlotState.Damaged)
        {
            nameField.SetTextWithoutNotify("DAMAGED SAVE");
            info.text = "This save was changed outside the game and can't be loaded";
        }
    }

    private void OnBar()
    {
        if (nameField.interactable) return;   // finishing a rename
        if (state == SaveSystem.SlotState.Empty)
        {
            SaveSystem.Create(slot);
            Refresh();
        }
        else if (state == SaveSystem.SlotState.Ok)
        {
            Picked?.Invoke(slot);
        }
    }

    private void StartRename()
    {
        if (state != SaveSystem.SlotState.Ok) return;
        nameField.interactable = true;
        nameField.Select();
        nameField.ActivateInputField();
    }

    private void FinishRename(string text)
    {
        nameField.interactable = false;
        if (state != SaveSystem.SlotState.Ok) return;
        text = (text ?? "").Trim();
        if (text.Length == 0) text = "Slot " + (slot + 1);
        if (text.Length > 20) text = text.Substring(0, 20);
        save.name = text;
        SaveSystem.Write(slot, save);
        Refresh();
    }

    private void ShowFile()
    {
        string path = SaveSystem.SlotPath(slot).Replace('/', '\\');
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\"");
#else
        Application.OpenURL("file://" + SaveSystem.Folder);
#endif
    }
}
