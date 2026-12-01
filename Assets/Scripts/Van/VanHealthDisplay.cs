using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Little screen on the dash with two arc gauges: engine and gearbox health.
// The arc shrinks and changes colour as health drops (green, yellow, orange, red).
// Each arc is a radial-filled Image; its fill origin is set so the gap sits at the bottom.
public class VanHealthDisplay : MonoBehaviour
{
    [Serializable]
    public class Gauge
    {
        public Image arc;
        public TMP_Text percent;
    }

    [SerializeField] private VanController van;
    [SerializeField] private Gauge engine;
    [SerializeField] private Gauge gearbox;

    [Tooltip("How much of a full circle the arc covers when at 100%.")]
    [SerializeField, Range(0.1f, 1f)] private float arcLength = 0.75f;

    [Header("Colours (above 75%, 50%, 25%, below)")]
    [SerializeField] private Color good = new Color(0.25f, 0.9f, 0.3f);
    [SerializeField] private Color okay = new Color(1f, 0.9f, 0.2f);
    [SerializeField] private Color worn = new Color(1f, 0.55f, 0.1f);
    [SerializeField] private Color bad = new Color(1f, 0.2f, 0.15f);

    private void LateUpdate()
    {
        if (van == null) return;
        Show(engine, van.EngineHealth01);
        Show(gearbox, van.GearHealth01);
    }

    private void Show(Gauge g, float health)
    {
        if (g == null || g.arc == null) return;
        health = Mathf.Clamp01(health);
        var c = ColorFor(health);
        g.arc.fillAmount = arcLength * health;
        g.arc.color = c;
        if (g.percent != null)
        {
            g.percent.text = Mathf.CeilToInt(health * 100f) + "%";
            g.percent.color = c;
        }
    }

    public Color ColorFor(float health) =>
        health > 0.75f ? good : health > 0.5f ? okay : health > 0.25f ? worn : bad;
}
