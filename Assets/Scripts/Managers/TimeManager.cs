using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// TimeManager / metronome: publishes BeatTickEvent using DSP timing and consults BeatConfig.
/// Designed to be lifecycle-managed by GameManager (Configure/Initialize/BindEvents/StartRuntime/StopRuntime).
/// </summary>
public class TimeManager : BaseManager
{
    [Header("Tempo")]
    [Tooltip("Beats Per Minute. Can be tuned in editor for testing.")]
    public float bpm = 120f;

    [Header("Beat Config (assigned by GameManager or in Inspector)")]
    public BeatConfig beatConfig; // pushed by GameManager when it has one

    [Header("Audio")]
    [Tooltip("Optional AudioClip to play on each beat (metronome sound)")]
    public AudioClip beatSound;
    [Range(0f, 1f)]
    public float beatVolume = 0.5f;

    // Delay between StartRuntime and beat 0, so the first click can be scheduled in time.
    private const double StartLeadInSeconds = 0.5;

    // Two sources take turns: the next click is scheduled on one while the other may still be
    // playing, so scheduling never cuts a click short (the pattern from Unity's PlayScheduled docs).
    private readonly AudioSource[] clickSources = new AudioSource[2];
    private int nextClickSource = 0;

    // Timing state. The beat grid is: lastBeatDSP (beat lastBeatIndex) and nextBeatDSP (the one after).
    private Coroutine metronomeCoroutine;
    private double lastBeatDSP = 0.0;
    private double nextBeatDSP = 0.0;
    private int lastBeatIndex = -1; // -1 until the first beat has fired

    public double SecondsPerBeat => 60.0 / Math.Max(1f, bpm);

    /// <summary>Half-width of the on-beat window, in seconds: a press within ± this of a beat is on the beat.</summary>
    public float OnBeatWindow => beatConfig != null ? Mathf.Abs(beatConfig.onBeatWindowSec) : 0.07f;

    #region BaseManager surface (minimal)
    public override void Configure(GameManager gm)
    {
        base.Configure(gm);
        
        for (int i = 0; i < clickSources.Length; i++)
        {
            clickSources[i] = gameObject.AddComponent<AudioSource>();
            clickSources[i].playOnAwake = false;
            clickSources[i].volume = beatVolume;
        }
        // BeatConfig might already be assigned by GameManager.AutoConfigureScene
        if (beatConfig == null)
        {
            DebugHelper.LogWarning("[TimeManager] No BeatConfig assigned: using a ±0.07 s on-beat window.");
        }
    }

    public override void Initialize()
    {
        base.Initialize();
        // nothing special for now
    }

    public override void BindEvents()
    {
        EventBus.Instance.Subscribe<PlayerDiedEvent>(OnPlayerDied);
    }

    public override void StartRuntime()
    {
        if (metronomeCoroutine != null) return;
        metronomeCoroutine = StartCoroutine(MetronomeLoop());
    }

    public override void StopRuntime()
    {
        if (metronomeCoroutine == null) return;
        StopCoroutine(metronomeCoroutine);
        metronomeCoroutine = null;
        foreach (var source in clickSources) source.Stop(); // cancels the click already scheduled
    }

    public override void UnbindEvents()
    {
        EventBus.Instance.Unsubscribe<PlayerDiedEvent>(OnPlayerDied);
    }

    // The metronome has nothing to drive once the player is dead.
    private void OnPlayerDied(PlayerDiedEvent _) => StopRuntime();
    #endregion

    #region Metronome loop
    private IEnumerator MetronomeLoop()
    {
        lastBeatIndex = -1;
        nextBeatDSP = AudioSettings.dspTime + StartLeadInSeconds;
        ScheduleClick(nextBeatDSP);

        while (true)
        {
            // Fires every beat that is due, so a frame hitch never drops or shifts a beat.
            bool beatFired = false;
            while (AudioSettings.dspTime >= nextBeatDSP)
            {
                lastBeatIndex++;
                lastBeatDSP = nextBeatDSP;
                nextBeatDSP += SecondsPerBeat;
                beatFired = true;

                EventBus.Instance.Publish(new BeatTickEvent
                {
                    beatIndex = lastBeatIndex,
                    dspTime = lastBeatDSP,
                    onBeatWindow = OnBeatWindow
                });
            }

            // The click for the next beat is handed to the audio system one beat early, so it
            // plays on the exact sample instead of on the first frame after the beat.
            if (beatFired) ScheduleClick(nextBeatDSP);

            yield return null;
        }
    }

    private void ScheduleClick(double dspTime)
    {
        if (beatSound == null) return; // the metronome runs silently without a click

        AudioSource source = clickSources[nextClickSource];
        source.clip = beatSound;
        source.PlayScheduled(dspTime);
        nextClickSource = (nextClickSource + 1) % clickSources.Length;
    }
    #endregion

    #region Beat judgement
    /// <summary>
    /// Judges a timestamp against the NEAREST beat: the last one fired or the next one due.
    /// A press slightly early is as on-beat as a press slightly late.
    /// Returns true and that beat's index when the timestamp is within ±onBeatWindowSec of it.
    /// </summary>
    public bool TryGetBeatAt(double dspTime, out int beatIndex)
    {
        beatIndex = -1;
        if (metronomeCoroutine == null) return false;

        double sinceLast = dspTime - lastBeatDSP;
        double untilNext = nextBeatDSP - dspTime;
        bool nextIsNearer = lastBeatIndex < 0 || untilNext < sinceLast;

        double distance = Math.Abs(nextIsNearer ? untilNext : sinceLast);
        if (distance > OnBeatWindow) return false;

        beatIndex = nextIsNearer ? lastBeatIndex + 1 : lastBeatIndex;
        return true;
    }
    #endregion
}