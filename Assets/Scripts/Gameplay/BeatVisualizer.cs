using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Beat HUD. Every beat lights its bar (beat number % bar count) exactly once, in one colour:
/// - green: an attack counted on this beat;
/// - red:   an off-beat attack was made while waiting for this beat;
/// - yellow: no attack; shown when the beat's on-beat window closes, since until then a
///   slightly late press could still make it green.
/// The lit bar then fades back to the base colour. The colours come from the combat system's own
/// judgement (AttackStartedEvent), never from judging the input here.
/// </summary>
public class BeatVisualizer : MonoBehaviour
{
    [Header("UI References")]
    public Image[] bars;

    [Header("Colours")]
    public Color baseColor = Color.white;    // idle bar
    public Color beatColor = Color.yellow;   // the beat passed without an attack
    public Color onBeatColor = Color.green;  // attack landed on the beat
    public Color offBeatColor = Color.red;   // attack was off the beat
    [Tooltip("Seconds a lit bar takes to fade back to the base colour (real time, so it also fades while the game is paused).")]
    public float flashDuration = 0.3f;

    private int lastTickBeat = -1;  // the last beat that played
    private int lastShownBeat = -1; // the last beat whose bar was lit; each beat is lit once, in order
    private int pendingBeat = -1;   // a beat that played and is still open for a late on-beat press
    private double pendingCloseDsp; // when that beat's on-beat window closes

    private float[] litAt;   // unscaled time each bar was lit; -infinity when idle
    private Color[] litColor;

    #region Unity Lifecycle
    private void Awake()
    {
        if (bars == null || bars.Length == 0)
        {
            DebugHelper.LogError("[BeatVisualizer] No bars assigned. Disabling the beat HUD.");
            enabled = false; // also skips OnEnable, so nothing subscribes
            return;
        }

        litAt = new float[bars.Length];
        litColor = new Color[bars.Length];
        ResetBars();
    }

    private void OnEnable()
    {
        EventBus.Instance.Subscribe<BeatTickEvent>(HandleBeat);
        EventBus.Instance.Subscribe<AttackStartedEvent>(HandleAttackStarted);
        EventBus.Instance.Subscribe<PlayerDiedEvent>(HandlePlayerDied);
    }

    private void OnDisable()
    {
        EventBus.Instance.Unsubscribe<BeatTickEvent>(HandleBeat);
        EventBus.Instance.Unsubscribe<AttackStartedEvent>(HandleAttackStarted);
        EventBus.Instance.Unsubscribe<PlayerDiedEvent>(HandlePlayerDied);
    }

    private void Update()
    {
        if (pendingBeat >= 0 && AudioSettings.dspTime >= pendingCloseDsp)
            ShowPendingBeat();

        // Only fading bars are touched: changing an Image's colour makes the canvas rebuild.
        float now = Time.unscaledTime;
        for (int i = 0; i < bars.Length; i++)
        {
            if (float.IsNegativeInfinity(litAt[i])) continue; // idle

            float t = (now - litAt[i]) / flashDuration;
            if (t >= 1f)
            {
                bars[i].color = baseColor;
                litAt[i] = float.NegativeInfinity;
            }
            else
            {
                bars[i].color = Color.Lerp(litColor[i], baseColor, t);
            }
        }
    }
    #endregion

    #region Event handlers
    private void HandleBeat(BeatTickEvent e)
    {
        lastTickBeat = e.beatIndex;
        pendingBeat = e.beatIndex;
        pendingCloseDsp = e.dspTime + e.onBeatWindow;
    }

    private void HandleAttackStarted(AttackStartedEvent e)
    {
        if (e.onBeat)
        {
            Show(e.beatIndex, onBeatColor); // may be the coming beat, when the press was slightly early
        }
        else
        {
            // An off-beat press can't be inside the last beat's window (it would be on the beat),
            // so it always counts against the beat the player is waiting for.
            Show(lastTickBeat + 1, offBeatColor);
        }
    }

    private void HandlePlayerDied(PlayerDiedEvent _)
    {
        pendingBeat = -1;
        ResetBars();
    }
    #endregion

    #region Bars
    private void ShowPendingBeat()
    {
        int beat = pendingBeat;
        pendingBeat = -1;
        Show(beat, beatColor); // ignored if an attack already lit it
    }

    /// <summary>Lights the bar of a beat, unless that beat (or a later one) was already shown.</summary>
    private void Show(int beat, Color color)
    {
        // A beat still waiting for its window to close is settled first, so beats stay in order.
        if (pendingBeat >= 0 && pendingBeat < beat) ShowPendingBeat();
        if (beat <= lastShownBeat) return;

        lastShownBeat = beat;
        int i = beat % bars.Length;
        litColor[i] = color;
        litAt[i] = Time.unscaledTime;
    }

    private void ResetBars()
    {
        for (int i = 0; i < bars.Length; i++)
        {
            litAt[i] = float.NegativeInfinity;
            bars[i].color = baseColor;
        }
    }
    #endregion
}
