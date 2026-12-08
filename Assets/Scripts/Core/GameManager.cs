using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Central orchestrator. Singleton that persists across scenes.
/// Every scene load (the first one included) goes through OnSceneLoaded, which is the
/// single place where managers are discovered, run through
/// Configure → Initialize → BindEvents, and started.
/// </summary>
[DefaultExecutionOrder(-100)]
public class GameManager : MonoBehaviour
{
    #region Singleton
    public static GameManager Instance { get; private set; }
    #endregion

    #region Types
    /// <summary>
    /// What the player is doing. Only Gameplay runs game time: in Dialog and Menu,
    /// Time.timeScale is 0 (physics, enemies and timed effects stop) while input,
    /// UI and the audio-clock metronome keep running.
    /// </summary>
    public enum GameState { Gameplay, Dialog, Menu }
    #endregion

    #region Managers (discovered in the loaded scene)
    [Header("Managers (found in the scene on every load)")]
    [SerializeField] public InputManager inputManager;
    [SerializeField] public TimeManager timeManager;
    [SerializeField] public LevelManager levelManager;
    [SerializeField] private UIManager uiManager;
    [SerializeField] private DialogManager dialogManager;

    [Header("Feature Toggles")]
    [SerializeField] private bool enableDialogManager = false;
    #endregion

    #region Inspector: Global Configs (ScriptableObjects)
    [Header("Global Config Assets (assign)")]
    [SerializeField] public CombatConfig combatConfig;
    [SerializeField] public BeatConfig beatConfig;
    [SerializeField] public MovementConfig movementConfig;
    #endregion

    #region Runtime State
    public Player MainPlayer { get; private set; }
    public GameState State { get; private set; } = GameState.Menu; // until the first scene is wired

    // Lifecycle calls run in list order: input, time, level, UI, dialog.
    private readonly List<BaseManager> managers = new();
    #endregion

    #region Unity lifecycle
    private void Awake()
    {
        // A reloaded scene brings its own GameManager; the persistent one wins.
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void OnEnable()
    {
        if (Instance != this) return;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        if (Instance != this) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        StopManagers();
    }
    #endregion

    #region Scene bootstrap
    /// <summary>
    /// Unity raises sceneLoaded after every scene object's Awake/OnEnable and before any
    /// Start, so everything wired here is ready by the time gameplay scripts reach Start.
    /// </summary>
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        StopManagers();
        DiscoverManagers();

        foreach (var m in managers) m.Configure(this);
        foreach (var m in managers) m.Initialize();
        foreach (var m in managers) m.BindEvents();

        MainPlayer = null;
        var scenePlayer = FindFirstObjectByType<Player>();
        if (scenePlayer != null) RegisterPlayer(scenePlayer);

        EnsureAudioListener();
        DebugHelper.LogManager($"{scene.name} wired: {string.Join(", ", managers.ConvertAll(m => m.GetType().Name))}; player: {(MainPlayer != null ? MainPlayer.name : "none")}");

        // Every level starts in Gameplay; a manager may switch to another state as it
        // starts (e.g. DialogManager opening a dialogue).
        ChangeState(GameState.Gameplay);
        foreach (var m in managers) m.StartRuntime();
    }

    private void DiscoverManagers()
    {
        inputManager  = FindFirstObjectByType<InputManager>();
        timeManager   = FindFirstObjectByType<TimeManager>();
        levelManager  = FindFirstObjectByType<LevelManager>();
        uiManager     = FindFirstObjectByType<UIManager>();
        dialogManager = enableDialogManager ? FindFirstObjectByType<DialogManager>() : null;

        managers.Clear();
        if (inputManager != null)  managers.Add(inputManager);
        if (timeManager != null)   managers.Add(timeManager);
        if (levelManager != null)  managers.Add(levelManager);
        if (uiManager != null)     managers.Add(uiManager);
        if (dialogManager != null) managers.Add(dialogManager);

        if (timeManager != null && beatConfig != null)
            timeManager.beatConfig = beatConfig;
    }

    /// <summary>
    /// Stops and unbinds the managers of the scene that is still alive.
    /// Managers destroyed by a scene unload have already done both in BaseManager.OnDisable.
    /// </summary>
    private void StopManagers()
    {
        foreach (var m in managers)
        {
            if (m == null) continue;
            m.StopRuntime();
            m.UnbindEvents();
        }
        managers.Clear();
    }
    #endregion

    #region Utilities & state transitions
    private void EnsureAudioListener()
    {
        AudioListener existingListener = FindFirstObjectByType<AudioListener>();
        if (existingListener == null)
        {
            Camera mainCamera = Camera.main ?? FindFirstObjectByType<Camera>();
            if (mainCamera != null)
            {
                mainCamera.gameObject.AddComponent<AudioListener>();
                DebugHelper.LogManager($"Added AudioListener to {mainCamera.name}");
            }
            else
            {
                gameObject.AddComponent<AudioListener>();
                DebugHelper.LogManager("Added AudioListener to GameManager (no camera found)");
            }
        }
    }

    /// <summary>
    /// The single place where a player (placed in the scene or spawned) gets its external
    /// dependencies. Managers always come from here; a config already assigned on the
    /// prefab is kept, otherwise the global one is used.
    /// </summary>
    public void RegisterPlayer(Player p)
    {
        if (p == null || MainPlayer == p) return;

        MainPlayer = p;

        var mover = p.GetComponent<PlayerMover2D>();
        mover.inputManager = inputManager;
        if (mover.movementConfig == null) mover.movementConfig = movementConfig;

        var pac = p.GetComponent<PlayerAttackController>();
        pac.timeManager = timeManager;
        if (pac.combatConfig == null) pac.combatConfig = combatConfig;
        if (pac.beatConfig == null)   pac.beatConfig = beatConfig;

        var weapon = p.GetComponentInChildren<Weapon>(true);
        if (weapon.combatConfig == null) weapon.combatConfig = combatConfig;

        EventBus.Instance.Publish(new PlayerSpawnedEvent { player = p });
    }

    /// <summary>
    /// Switches the game state, sets the time scale for it and publishes
    /// GameStateChangedEvent. Managers keep running in every state; systems that should
    /// stop outside Gameplay listen to the event.
    /// </summary>
    public void ChangeState(GameState next)
    {
        if (State == next) return;

        var previous = State;
        State = next;
        Time.timeScale = next == GameState.Gameplay ? 1f : 0f;
        DebugHelper.LogManager($"Game state changed: {previous} → {next}");

        EventBus.Instance.Publish(new GameStateChangedEvent { from = previous, to = next });
    }
    #endregion
}