using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The chat box (HUD middle right, and on the lobby page). Faint until something happens:
// Enter opens it to type (Enter sends, Esc closes), a new message makes everyone's box clear for a while.
// While someone types, "Name . . ." shows at the bottom with the dots hopping.
// Put it on an empty RectTransform; it builds itself.
public class ChatBox : MonoBehaviour
{
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private float fontSize = 22f;
    [SerializeField] private int visibleLines = 8;
    [Tooltip("How long the box stays clear after a new message (s).")]
    [SerializeField] private float showFor = 8f;
    [SerializeField, Range(0f, 1f)] private float idleAlpha = 0.4f;

    // Any chat box is open for typing (gameplay keys and push to talk stop).
    public static bool Typing { get; private set; }
    public static int ClosedFrame { get; private set; } = -10;

    private CanvasGroup group;
    private Image back;
    private TMP_Text log, typingLine;
    private TMP_InputField input;
    private InputAction openKey;
    private bool open;
    private int openedFrame;
    private float lastMessage = -100f;
    private int shownCount = -1;

    private void Awake()
    {
        Build();
        openKey = InputSystem.actions != null ? InputSystem.actions.FindAction("Comms/OpenChat") : null;
        if (openKey != null) openKey.actionMap.Enable();
    }

    private void OnEnable()
    {
        if (ChatService.Instance != null) ChatService.Instance.Received += OnReceived;
        shownCount = -1;
    }

    private void OnDisable()
    {
        if (ChatService.Instance != null) ChatService.Instance.Received -= OnReceived;
        if (open) Close();
    }

    private void OnReceived(ChatService.Line line) => lastMessage = Time.unscaledTime;

    private void Update()
    {
        var chat = ChatService.Instance;
        bool live = chat != null && chat.InSession;
        if (!live && open) Close();

        // open with Enter (not over another menu)
        if (live && !open && openKey != null && openKey.WasPressedThisFrame() && !OtherMenuOpen()) Open();
        if (open)
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
            else
            {
                if (!input.isFocused && Time.frameCount > openedFrame + 1) input.ActivateInputField();
                if (chat != null) chat.SetTyping(input.text.Length > 0);
            }
        }

        RefreshLog(chat);
        RefreshTyping(chat);

        bool recent = Time.unscaledTime - lastMessage < showFor;
        float target = open ? 1f : recent ? 1f : idleAlpha;
        if (!live) target = 0f;
        group.alpha = Mathf.MoveTowards(group.alpha, target, Time.unscaledDeltaTime * (target > group.alpha ? 6f : 1.2f));
        back.color = new Color(0f, 0f, 0f, open ? 0.55f : 0.25f);
    }

    private static bool OtherMenuOpen() => PauseMenu.IsOpen || ReviveMenu.IsOpen || RebindButton.IsRebinding || DayScreens.SummaryVisible;

    private void Open()
    {
        open = true;
        Typing = true;
        VoiceChat.KeysBlocked = true;
        openedFrame = Time.frameCount;
        input.gameObject.SetActive(true);
        input.text = "";
    }

    private void Close()
    {
        open = false;
        Typing = false;
        VoiceChat.KeysBlocked = false;
        ClosedFrame = Time.frameCount;
        input.text = "";
        input.DeactivateInputField();
        input.gameObject.SetActive(false);
        if (ChatService.Instance != null) ChatService.Instance.SetTyping(false);
    }

    private void Submit(string text)
    {
        if (!open) return;
        if (Time.frameCount <= openedFrame) return;   // the Enter that opened it
        if (ChatService.Instance != null) ChatService.Instance.Say(text);
        Close();
    }

    private void RefreshLog(ChatService chat)
    {
        int count = chat != null ? chat.Lines.Count : 0;
        if (count == shownCount) return;
        shownCount = count;
        var sb = new StringBuilder();
        for (int i = Mathf.Max(0, count - visibleLines); i < count; i++)
        {
            var l = chat.Lines[i];
            if (sb.Length > 0) sb.Append('\n');
            sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(ChatService.ColorOf(l.Sender))).Append("><b>")
              .Append(Escape(l.Name)).Append("</b></color>: ").Append(Escape(l.Text));
        }
        log.text = sb.ToString();
    }

    private void RefreshTyping(ChatService chat)
    {
        var sb = new StringBuilder();
        if (chat != null)
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            foreach (var kv in chat.Typing)
            {
                if (nm != null && kv.Key == nm.LocalClientId) continue;
                if (sb.Length > 0) sb.Append("   ");
                sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(ChatService.ColorOf(kv.Key))).Append('>').Append(Escape(kv.Value)).Append("</color> ");
                for (int d = 0; d < 3; d++)
                {
                    // each dot hops in turn
                    float hop = Mathf.Max(0f, Mathf.Sin(Time.unscaledTime * 7f - d * 0.9f));
                    sb.Append("<voffset=").Append((hop * 0.35f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).Append("em>.</voffset>");
                }
            }
        }
        typingLine.text = sb.ToString();
    }

    private static string Escape(string s) => (s ?? "").Replace("<", "<​");

    // ---------------- building ----------------

    private void Build()
    {
        var root = (RectTransform)transform;
        group = gameObject.GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;   // the input field below takes clicks on its own
        group.interactable = true;
        group.ignoreParentGroups = false;
        back = gameObject.GetComponent<Image>();
        if (back == null) back = gameObject.AddComponent<Image>();
        back.raycastTarget = false;

        log = MakeText("Log", root, TextAlignmentOptions.BottomLeft);
        var lr = log.rectTransform;
        lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
        lr.offsetMin = new Vector2(12f, 74f); lr.offsetMax = new Vector2(-12f, -10f);
        log.textWrappingMode = TextWrappingModes.Normal;
        log.overflowMode = TextOverflowModes.Truncate;
        log.verticalAlignment = VerticalAlignmentOptions.Bottom;

        typingLine = MakeText("Typing", root, TextAlignmentOptions.Left);
        var tr = typingLine.rectTransform;
        tr.anchorMin = new Vector2(0f, 0f); tr.anchorMax = new Vector2(1f, 0f); tr.pivot = new Vector2(0.5f, 0f);
        tr.anchoredPosition = new Vector2(0f, 44f); tr.sizeDelta = new Vector2(-24f, 28f);
        typingLine.fontSize = fontSize * 0.85f;

        // input line at the bottom
        var field = new GameObject("Input", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
        field.SetParent(root, false);
        field.anchorMin = new Vector2(0f, 0f); field.anchorMax = new Vector2(1f, 0f); field.pivot = new Vector2(0.5f, 0f);
        field.anchoredPosition = new Vector2(0f, 8f); field.sizeDelta = new Vector2(-16f, 34f);
        field.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.08f);
        var area = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
        area.SetParent(field, false);
        area.anchorMin = Vector2.zero; area.anchorMax = Vector2.one; area.offsetMin = new Vector2(8f, 2f); area.offsetMax = new Vector2(-8f, -2f);
        var placeholder = MakeText("Placeholder", area, TextAlignmentOptions.Left);
        placeholder.text = "Say something...";
        placeholder.color = new Color(1f, 1f, 1f, 0.3f);
        Fill(placeholder.rectTransform);
        var text = MakeText("Text", area, TextAlignmentOptions.Left);
        Fill(text.rectTransform);
        input = field.gameObject.AddComponent<TMP_InputField>();
        input.textViewport = area;
        input.textComponent = text;
        input.placeholder = placeholder;
        input.characterLimit = ChatService.MaxLength;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.richText = false;
        input.restoreOriginalTextOnEscape = false;
        if (font != null) input.fontAsset = font;
        input.onSubmit.AddListener(Submit);
        field.gameObject.SetActive(false);
    }

    private TMP_Text MakeText(string name, Transform parent, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.fontSize = fontSize;
        t.alignment = align;
        t.color = new Color(0.92f, 0.92f, 0.9f);
        t.richText = true;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }

    private static void Fill(RectTransform r)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
    }
}
