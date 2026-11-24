using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Beat HUD: bar (beat % bars) lights up when its beat plays. An attack turns the bar of the
/// beat it counted for green, which can be the NEXT bar when the press was slightly early, and
/// that bar stays green instead of turning yellow when its beat arrives. An off-beat attack
/// turns the current bar red. The colours show the combat system's own judgement
/// (AttackStartedEvent) instead of re-judging the input here.
/// </summary>
public class BeatVisualizer : MonoBehaviour
{
    [Header("UI References")]
    public Image[] bars;
    public Color beatColor = Color.yellow;   // bar lit by the beat itself
    public Color baseColor = Color.white;    // idle bar
    public Color onBeatColor = Color.green;  // attack landed on the beat
    public Color offBeatColor = Color.red;   // attack was off the beat
    public float flashDuration = 0.3f;

    private int lastTickBeat = -1; // index of the last beat that played
    private int lastHitBeat = -1;  // index of the last beat an on-beat attack counted for
    private Coroutine activeFlash;

    private void Start()
    {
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

    private void HandleBeat(BeatTickEvent e)
    {
        lastTickBeat = e.beatIndex;
        if (lastHitBeat == e.beatIndex) return; // already hit early: keep it green

        FlashBar(BarFor(e.beatIndex), beatColor);
    }

    private void HandleAttackStarted(AttackStartedEvent e)
    {
        if (e.onBeat)
        {
            lastHitBeat = e.beatIndex;
            FlashBar(BarFor(e.beatIndex), onBeatColor);
        }
        else
        {
            FlashBar(BarFor(Mathf.Max(lastTickBeat, 0)), offBeatColor);
        }
    }

    private Image BarFor(int beatIndex) => bars[beatIndex % bars.Length];

    private void HandlePlayerDied(PlayerDiedEvent _)
    {
        if (activeFlash != null)
        {
            StopCoroutine(activeFlash);
            activeFlash = null;
        }
        ResetBars();
    }

    private void FlashBar(Image bar, Color flashColor)
    {
        if (activeFlash != null) StopCoroutine(activeFlash);
        ResetBars();
        activeFlash = StartCoroutine(FlashCoroutine(bar, flashColor));
    }

    private IEnumerator FlashCoroutine(Image bar, Color flashColor)
    {
        bar.color = flashColor;
        yield return new WaitForSeconds(flashDuration);
        bar.color = baseColor;
        activeFlash = null;
    }

    private void ResetBars()
    {
        foreach (var bar in bars)
            bar.color = baseColor;
    }
}
