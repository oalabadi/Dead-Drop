using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// Dark screen with "LOADING..." in the corner, shown while a scene loads.
// The prefab lives in Assets/Resources/UI/LoadingScreen.prefab so any script can use it:
//   LoadingScreen.Load("SampleScene", whenLoaded: StartHosting, waitFor: () => connected);
public class LoadingScreen : MonoBehaviour
{
    private const string PrefabPath = "UI/LoadingScreen";

    [SerializeField] private CanvasGroup group;
    [SerializeField] private float fadeTime = 0.25f;
    [Tooltip("Stays up at least this long so it doesn't just flash.")]
    [SerializeField] private float minimumTime = 0.8f;
    [Tooltip("Gives up waiting (e.g. for a connection) after this many seconds.")]
    [SerializeField] private float waitTimeout = 15f;

    private static LoadingScreen current;
    public static bool IsShowing => current != null;
    private bool overlayOnly;

    // Just the screen, no scene load of its own (used while the host moves everyone into the game).
    public static void Show()
    {
        if (current != null) return;
        var prefab = Resources.Load<LoadingScreen>(PrefabPath);
        if (prefab == null) return;
        current = Instantiate(prefab);
        current.overlayOnly = true;
        DontDestroyOnLoad(current.gameObject);
        current.StartCoroutine(current.Fade(0f, 1f));
    }

    public static void Hide()
    {
        if (current == null || !current.overlayOnly) return;
        var screen = current;
        current = null;
        screen.StartCoroutine(screen.FadeAndDestroy());
    }

    private IEnumerator FadeAndDestroy()
    {
        yield return Fade(group.alpha, 0f);
        Destroy(gameObject);
    }

    // Loads a scene behind the loading screen. 'whenLoaded' runs right after the scene is in
    // (start hosting / joining); the screen then stays up until 'waitFor' says we're ready.
    public static void Load(string scene, Action whenLoaded = null, Func<bool> waitFor = null)
    {
        if (current != null)
        {
            // Already loading: do this one right after (e.g. a failed join going back to the menu).
            current.next = new Request { Scene = scene, WhenLoaded = whenLoaded, WaitFor = waitFor };
            return;
        }
        var prefab = Resources.Load<LoadingScreen>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError("LoadingScreen prefab missing at Resources/" + PrefabPath);
            SceneManager.LoadScene(scene);
            whenLoaded?.Invoke();
            return;
        }
        current = Instantiate(prefab);
        DontDestroyOnLoad(current.gameObject);
        current.StartCoroutine(current.Run(scene, whenLoaded, waitFor));
    }

    private class Request
    {
        public string Scene;
        public Action WhenLoaded;
        public Func<bool> WaitFor;
    }

    private Request next;

    private IEnumerator Run(string scene, Action whenLoaded, Func<bool> waitFor)
    {
        float started = Time.unscaledTime;
        Time.timeScale = 1f;

        yield return Fade(0f, 1f);

        var request = new Request { Scene = scene, WhenLoaded = whenLoaded, WaitFor = waitFor };
        while (request != null)
        {
            var op = SceneManager.LoadSceneAsync(request.Scene);
            while (!op.isDone)
                yield return null;

            request.WhenLoaded?.Invoke();

            float waitStart = Time.unscaledTime;
            while (next == null && request.WaitFor != null && !request.WaitFor() && Time.unscaledTime - waitStart < waitTimeout)
                yield return null;

            request = next;
            next = null;
        }

        while (Time.unscaledTime - started < minimumTime)
            yield return null;

        yield return Fade(1f, 0f);
        current = null;
        Destroy(gameObject);
    }

    private IEnumerator Fade(float from, float to)
    {
        for (float t = 0f; t < fadeTime; t += Time.unscaledDeltaTime)
        {
            group.alpha = Mathf.Lerp(from, to, t / fadeTime);
            yield return null;
        }
        group.alpha = to;
    }
}
