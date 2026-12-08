using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Sets up the level: spawns the player and enemies at inspector-defined points and
/// publishes spawn events. Restarts or quits when the UI asks for it.
/// </summary>
public class LevelManager : BaseManager
{
    #region Inspector
    [Header("Prefabs (assign in inspector)")]
    public GameObject playerPrefab;
    public GameObject[] enemyPrefabs;

    [Header("Spawn points (assign transforms in inspector)")]
    public Transform[] playerSpawnPoints;
    public Transform[] enemySpawnPoints;

    [Header("Runtime Controls")]
    [SerializeField]
    private bool autoSpawnEnemies = false;
    #endregion

    #region Private
    bool isRunning = false;
    #endregion

    #region Lifecycle
    public override void Configure(GameManager gm)
    {
        base.Configure(gm);
    }

    public override void Initialize()
    {
        if (playerPrefab == null) DebugHelper.LogWarning("LevelManager: playerPrefab not assigned.");
        if (enemyPrefabs == null || enemyPrefabs.Length == 0) DebugHelper.LogWarning("LevelManager: no enemyPrefabs assigned.");
        if (playerSpawnPoints == null || playerSpawnPoints.Length == 0) DebugHelper.LogWarning("LevelManager: no player spawn points assigned.");
        if (enemySpawnPoints == null || enemySpawnPoints.Length == 0) DebugHelper.LogWarning("LevelManager: no enemy spawn points assigned.");
    }

    public override void BindEvents()
    {
        EventBus.Instance.Subscribe<RestartRequestedEvent>(RestartGame);
        EventBus.Instance.Subscribe<QuitRequestedEvent>(ExitGame);
    }

    public override void StartRuntime()
    {
        if (isRunning) return;
        isRunning = true;

        // Spawn player if none exists
        if (gameManager != null && gameManager.MainPlayer == null)
        {
            var sp = FirstValid(playerSpawnPoints);
            if (!playerPrefab) DebugHelper.LogError("LevelManager: Cannot spawn player (no prefab).");
            else if (!sp) DebugHelper.LogError("LevelManager: Cannot spawn player (no valid spawn point).");
            else SpawnPlayer(sp.position);
        }

        if (autoSpawnEnemies)
        {
            // Spawn identical enemy minions at every valid spawn point using prefab[0]
            if (enemyPrefabs == null || enemyPrefabs.Length == 0 || enemyPrefabs[0] == null)
            {
                DebugHelper.LogWarning("LevelManager: enemyPrefabs[0] not assigned — minions not spawned.");
            }
            else if (enemySpawnPoints != null && enemySpawnPoints.Length > 0)
            {
                int spawned = 0;
                foreach (var spawnPoint in enemySpawnPoints)
                {
                    if (!spawnPoint) continue;
                    if (SpawnEnemy(0, spawnPoint.position) != null) spawned++;
                }
                DebugHelper.LogManager($"Spawned {spawned} enemies.");
            }
        }
    }

    public override void StopRuntime()
    {
        isRunning = false;
    }

    public override void UnbindEvents()
    {
        EventBus.Instance.Unsubscribe<RestartRequestedEvent>(RestartGame);
        EventBus.Instance.Unsubscribe<QuitRequestedEvent>(ExitGame);
    }

    #endregion

    #region Spawning
    public Player SpawnPlayer(Vector3 worldPos)
    {
        if (!playerPrefab)
        {
            DebugHelper.LogWarning("LevelManager: playerPrefab not assigned.");
            return null;
        }

        var go = Instantiate(playerPrefab, worldPos, Quaternion.identity);
        var player = go.GetComponent<Player>();
        if (!player)
        {
            Destroy(go); // Clean up the instantiated GameObject to prevent memory leak
            DebugHelper.LogWarning("Spawned player prefab does not contain Player component.");
            return null;
        }

        // RegisterPlayer wires the player and publishes PlayerSpawnedEvent.
        gameManager.RegisterPlayer(player);

        return player;
    }

    public Enemy SpawnEnemy(int prefabIndex, Vector3 worldPos)
    {
        if (enemyPrefabs == null || enemyPrefabs.Length == 0)
        {
            DebugHelper.LogWarning("LevelManager: no enemyPrefabs assigned.");
            return null;
        }

        if (prefabIndex < 0 || prefabIndex >= enemyPrefabs.Length)
        {
            DebugHelper.LogWarning($"LevelManager: invalid enemy prefab index {prefabIndex}.");
            return null;
        }

        var prefab = enemyPrefabs[prefabIndex];
        if (!prefab)
        {
            DebugHelper.LogWarning($"LevelManager: enemy prefab at index {prefabIndex} is null.");
            return null;
        }

        var go = Instantiate(prefab, worldPos, Quaternion.identity);
        var enemy = go.GetComponent<Enemy>();
        if (!enemy)
        {
            DebugHelper.LogWarning("Spawned enemy prefab missing Enemy component.");
            Destroy(go);
            return null;
        }

        EventBus.Instance?.Publish(new EnemySpawnedEvent { enemy = enemy });
        return enemy;
    }

    public void SpawnEnemyAtIndexToFirstPoint(int prefabIndex)
    {
        var sp = FirstValid(enemySpawnPoints);
        if (!sp) return;
        SpawnEnemy(prefabIndex, sp.position);
    }

    private Transform FirstValid(Transform[] points)
    {
        if (points == null) return null;
        foreach (var t in points) if (t) return t;
        return null;
    }
    #endregion

    #region Restart / quit (requested from the UI)
    private void RestartGame(RestartRequestedEvent e)
    {
        DebugHelper.LogManager("Restarting game...");
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    private void ExitGame(QuitRequestedEvent e)
    {
        DebugHelper.LogManager("Exiting game...");
    #if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
    #else
        Application.Quit();
    #endif
    }
    #endregion
}