using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Owns the UI that reacts to the game: the game-over screen and floating combat text.
/// It shows things and passes the player's choices on as events; it doesn't restart or
/// quit anything itself (LevelManager does).
/// </summary>
public class UIManager : BaseManager
{
    #region Inspector
    [Header("Game over")]
    [Tooltip("Instantiated when the player dies: a Screen Space - Overlay canvas with the dimmed panel and the text.")]
    [SerializeField] private GameObject gameOverScreenPrefab;
    [Tooltip("Seconds the game-over screen ignores Submit and Cancel, so a button still pressed from the fight doesn't choose for the player.")]
    [SerializeField] private float gameOverInputDelay = 0.5f;

    [Header("Floating combat text")]
    [SerializeField] private float floatingTextDuration = 1f;
    [Tooltip("World units above the target where the text appears.")]
    [SerializeField] private float floatingTextOffsetY = 1f;
    [SerializeField] private float floatingTextFontSize = 3f;
    [Tooltip("Draws the text above the sprites.")]
    [SerializeField] private int floatingTextSortingOrder = 100;
    #endregion

    #region Private
    private GameObject gameOverScreen;
    private float gameOverShownAt;

    private struct FloatingText
    {
        public TextMeshPro text;
        public Color color;
        public float elapsed;
    }

    private readonly List<FloatingText> activeTexts = new();
    private readonly Stack<TextMeshPro> idleTexts = new();
    #endregion

    #region Lifecycle
    public override void Initialize()
    {
        if (gameOverScreenPrefab == null)
            throw new MissingReferenceException("UIManager: assign the Game Over Screen prefab.");
    }

    public override void BindEvents()
    {
        EventBus.Instance.Subscribe<PlayerDiedEvent>(HandlePlayerDied);
        EventBus.Instance.Subscribe<DamageApplied>(HandleDamageApplied);
        EventBus.Instance.Subscribe<SubmitPressedEvent>(HandleSubmit);
        EventBus.Instance.Subscribe<CancelPressedEvent>(HandleCancel);
    }

    public override void UnbindEvents()
    {
        EventBus.Instance.Unsubscribe<PlayerDiedEvent>(HandlePlayerDied);
        EventBus.Instance.Unsubscribe<DamageApplied>(HandleDamageApplied);
        EventBus.Instance.Unsubscribe<SubmitPressedEvent>(HandleSubmit);
        EventBus.Instance.Unsubscribe<CancelPressedEvent>(HandleCancel);
    }
    #endregion

    #region Game over
    private void HandlePlayerDied(PlayerDiedEvent e)
    {
        if (gameOverScreen != null) return;

        DebugHelper.LogManager($"{e.player.name} died: game over screen.");
        gameOverScreen = Instantiate(gameOverScreenPrefab);
        gameOverShownAt = Time.unscaledTime; // game time stops in Menu
        gameManager.ChangeState(GameManager.GameState.Menu); // freezes the level behind the screen
    }

    private bool GameOverAcceptsInput =>
        gameOverScreen != null && Time.unscaledTime - gameOverShownAt >= gameOverInputDelay;

    private void HandleSubmit(SubmitPressedEvent e)
    {
        if (GameOverAcceptsInput) EventBus.Instance.Publish(new RestartRequestedEvent());
    }

    private void HandleCancel(CancelPressedEvent e)
    {
        if (GameOverAcceptsInput) EventBus.Instance.Publish(new QuitRequestedEvent());
    }
    #endregion

    #region Floating combat text
    private void HandleDamageApplied(DamageApplied e)
    {
        if (e.killingBlow) ShowFloatingText(e.target.transform.position, "DEAD", Color.red);
    }

    /// <summary>
    /// Shows text above a world position that fades out over floatingTextDuration.
    /// Text objects are reused, so a fight doesn't create and destroy one per hit.
    /// </summary>
    public void ShowFloatingText(Vector3 worldPosition, string message, Color color)
    {
        TextMeshPro text = idleTexts.Count > 0 ? idleTexts.Pop() : CreateText();
        text.transform.position = worldPosition + Vector3.up * floatingTextOffsetY;
        text.text = message;
        text.color = color;
        text.gameObject.SetActive(true);
        activeTexts.Add(new FloatingText { text = text, color = color, elapsed = 0f });
    }

    private TextMeshPro CreateText()
    {
        var go = new GameObject("FloatingText");
        go.transform.SetParent(transform, false);
        var text = go.AddComponent<TextMeshPro>();
        text.fontSize = floatingTextFontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(4f, 1f); // wide enough that short words don't wrap
        text.sortingOrder = floatingTextSortingOrder;
        return text;
    }

    private void Update()
    {
        // Backwards, so a finished text can be removed while iterating.
        for (int i = activeTexts.Count - 1; i >= 0; i--)
        {
            FloatingText entry = activeTexts[i];
            entry.elapsed += Time.deltaTime;

            if (entry.elapsed >= floatingTextDuration)
            {
                entry.text.gameObject.SetActive(false);
                idleTexts.Push(entry.text);
                activeTexts.RemoveAt(i);
                continue;
            }

            Color faded = entry.color;
            faded.a = 1f - entry.elapsed / floatingTextDuration;
            entry.text.color = faded;
            activeTexts[i] = entry;
        }
    }
    #endregion
}
