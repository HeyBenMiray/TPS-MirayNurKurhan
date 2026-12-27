using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Unity.AI.Navigation;
using UnityEngine.AI;

using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
[DefaultExecutionOrder(100)]
public sealed class TPSGameUI : MonoBehaviour
{
    private const float RunDuration = 180f;
    private PlayerHealth playerHealth;
    private WeaponController weapon;
    private Text healthText;
    private Text ammoText;
    private Text weaponListText;
    private Text timerText;
    private Text enemyText;
    private Text resultText;
    private GameObject resultPanel;
    private float timeRemaining = RunDuration;
    private int kills;
    private bool gameEnded;
    private bool started;
    private GameObject startPanel;
    private GameObject crosshair;
    private WeaponChange weaponChange;
    private EnemySpawner spawner;
    private ExitZone exitZone;
    private Keycard keycard;
    private Text keycardText;
    private Text exitWarning;


    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "TPS_WorkingCopy") return;
        if (FindFirstObjectByType<TPSGameUI>() != null) return;
        new GameObject("TPS Game UI").AddComponent<TPSGameUI>();
    }

    private void Start()
    {
        BuildRuntimeNavMesh();
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        BuildUI();
        playerHealth = FindFirstObjectByType<PlayerHealth>();
        weapon = FindFirstObjectByType<WeaponController>();
        weaponChange = FindFirstObjectByType<WeaponChange>();
        if (playerHealth != null) playerHealth.Died += HandlePlayerDied;

        EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        spawner = FindFirstObjectByType<EnemySpawner>();
        if (spawner != null) spawner.EnemySpawned += RegisterSpawnedEnemy;
        exitZone = FindFirstObjectByType<ExitZone>();
        keycard = FindFirstObjectByType<Keycard>();
        foreach (EnemyHealth enemy in enemies) enemy.Died += HandleEnemyDied;
        if (exitZone == null) Debug.LogError("TPS setup: no exit zone found.");
        if (keycard == null) Debug.LogError("TPS setup: no keycard found.");
        UpdateHud();
    }

    private void BuildRuntimeNavMesh()
    {
        GameObject ground = GameObject.Find("Ground");
        int groundLayer = ground != null ? ground.layer : 0;
        Collider groundCollider = ground != null ? ground.GetComponent<Collider>() : null;
        Bounds floorBounds = groundCollider != null ? groundCollider.bounds : new Bounds(Vector3.zero, new Vector3(20f, 0.2f, 20f));

        // Use a simple box for navigation collection so weapon render meshes never enter the bake.
        GameObject walkableFloor = new GameObject("Runtime Walkable Floor");
        walkableFloor.layer = groundLayer;
        walkableFloor.transform.position = new Vector3(floorBounds.center.x, floorBounds.min.y - 0.1f, floorBounds.center.z);
        BoxCollider floorCollider = walkableFloor.AddComponent<BoxCollider>();
        floorCollider.size = new Vector3(floorBounds.size.x, 0.2f, floorBounds.size.z);

        GameObject navObject = new GameObject("Runtime NavMesh Surface");
        NavMeshSurface surface = navObject.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.All;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.layerMask = (1 << groundLayer) | LayerMask.GetMask("Environment");

        bool groundWasEnabled = groundCollider != null && groundCollider.enabled;
        try
        {
            if (groundCollider != null) groundCollider.enabled = false;
            surface.BuildNavMesh();
        }
        finally
        {
            if (groundCollider != null) groundCollider.enabled = groundWasEnabled;
            floorCollider.enabled = false;
            Destroy(walkableFloor);
        }

        foreach (EnemyAI enemy in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None))
        {
            if (!enemy.SnapToNavMesh())
                Debug.LogError($"TPS setup: {enemy.name} could not find a NavMesh near its start position.", enemy);
        }
    }

    private void LateUpdate()
    {
        if (!started || gameEnded || Camera.main == null) return;
        if (!Camera.main.TryGetComponent(out SimpleTPSCamera orbit)) return;
        var rect = (RectTransform)crosshair.transform;
        rect.anchorMin = rect.anchorMax = orbit.AimViewport;
        rect.anchoredPosition = Vector2.zero;
    }

    private void Update()
    {
        if (!started || gameEnded) return;
        timeRemaining -= Time.deltaTime;
        if (timeRemaining <= 0f)
        {
            EndGame(false, "TIME UP");
            return;
        }

        if (keycard != null) keycard.TryCollect(playerHealth);
        bool hasKeycard = keycard != null && keycard.Collected;
        bool atExit = exitZone != null && exitZone.ContainsPlayer(playerHealth);
        exitWarning.gameObject.SetActive(atExit && !hasKeycard);

        if (atExit && hasKeycard) EndGame(true, "EXIT REACHED");
        else if (spawner != null && !spawner.Tick(RunDuration - timeRemaining))
        {
            Debug.LogError("Enemy spawn failed: check the spawn prefab and NavMesh.");
            EndGame(false, "SPAWN ERROR");
        }
        UpdateHud();
    }

    private void OnDestroy()
    {
        if (playerHealth != null) playerHealth.Died -= HandlePlayerDied;
        if (spawner != null) spawner.EnemySpawned -= RegisterSpawnedEnemy;
    }

    private void RegisterSpawnedEnemy(EnemyHealth enemy) => enemy.Died += HandleEnemyDied;

    private void HandlePlayerDied() => EndGame(false, "YOU WERE DOWNED");

    private void HandleEnemyDied()
    {
        kills++;
        UpdateHud();
        
    }

    private void UpdateHud()
    {
        if (healthText != null)
            healthText.text = playerHealth != null ? $"HEALTH  {Mathf.CeilToInt(playerHealth.CurrentHealth)} / {Mathf.CeilToInt(playerHealth.MaxHealth)}" : "HEALTH  --";
        if (ammoText != null)
        {
            string weaponName = weaponChange != null ? weaponChange.CurrentWeaponName : "PISTOL";
            ammoText.text = weapon != null ? $"{weaponName}\nAMMO {weapon.CurrentAmmo} / {weapon.ReserveAmmo}    [R] RELOAD" : "NO WEAPON\nAMMO --";
        }
        if (timerText != null)
        {
            int seconds = Mathf.CeilToInt(Mathf.Max(0f, timeRemaining));
            timerText.text = $"TIME  {seconds / 60:00}:{seconds % 60:00}";
        }
        if (enemyText != null) enemyText.text = $"KILLS  {kills}";
        if (keycardText != null)
        {
            bool collected = keycard != null && keycard.Collected;
            keycardText.text = collected ? "KEYCARD: 1/1" : "KEYCARD: 0/1";
            keycardText.color = collected ? new Color(.45f, 1f, .55f) : new Color(1f, .85f, .2f);
        }
    }
    private void StartGame()
    {
        started = true;
        startPanel.SetActive(false);
        crosshair.SetActive(true);
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }


    private void EndGame(bool won, string message)
    {
        if (gameEnded) return;
        gameEnded = true;
        crosshair.SetActive(false);
        if (exitWarning != null) exitWarning.gameObject.SetActive(false);
        resultPanel.SetActive(true);
        resultText.text = (won ? "VICTORY\n" : "DEFEAT\n") + message + $"\nKILLS: {kills}";
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void BuildUI()
    {
        GameObject canvasObject = new GameObject("HUD Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        if (FindFirstObjectByType<EventSystem>() == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        crosshair = new GameObject("Crosshair", typeof(RectTransform));
        crosshair.transform.SetParent(canvas.transform, false);
        var center = (RectTransform)crosshair.transform;
        center.anchorMin = center.anchorMax = center.pivot = new Vector2(0.5f, 0.5f);
        center.anchoredPosition = Vector2.zero;
        AddCrosshairBar(center, 23, 1.5f, Color.red);
        AddCrosshairBar(center, 1.5f, 23, Color.red);
        crosshair.SetActive(false);

        healthText = CreateText(canvas.transform, "Health", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(34f, -28f), new Vector2(520f, 54f), 28, TextAnchor.UpperLeft);
        ammoText = CreateText(canvas.transform, "Ammo", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-34f, -28f), new Vector2(600f, 84f), 26, TextAnchor.UpperRight);
        timerText = CreateText(canvas.transform, "Timer", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(280f, 54f), 28, TextAnchor.UpperCenter);
        enemyText = CreateText(canvas.transform, "Enemies", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -82f), new Vector2(280f, 46f), 22, TextAnchor.UpperCenter);

        keycardText = CreateText(canvas.transform, "Keycard Status", new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0f, -125f), new Vector2(320f, 44f), 22, TextAnchor.UpperCenter);
        exitWarning = CreateText(canvas.transform, "Exit Warning", new Vector2(.5f, 0f), new Vector2(.5f, 0f), new Vector2(0f, 120f), new Vector2(800f, 54f), 28, TextAnchor.MiddleCenter);
        exitWarning.text = "Find the keycard first!";
        exitWarning.color = new Color(1f, .85f, .2f);
        exitWarning.gameObject.SetActive(false);

        weaponListText = CreateText(canvas.transform, "Weapon List", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(34f, -96f), new Vector2(420f, 190f), 20, TextAnchor.UpperLeft);
        weaponListText.text = "WEAPONS\n1 - PISTOL\n2 - RIFLE\nSCROLL - SWITCH";

        startPanel = new GameObject("Start Panel", typeof(RectTransform), typeof(Image));
        startPanel.transform.SetParent(canvas.transform, false);
        RectTransform startRect = startPanel.GetComponent<RectTransform>();
        startRect.anchorMin = Vector2.zero; startRect.anchorMax = Vector2.one;
        startRect.offsetMin = Vector2.zero; startRect.offsetMax = Vector2.zero;
        startPanel.GetComponent<Image>().color = new Color(0.02f, 0.04f, 0.08f, 0.94f);
        Text controls = CreateText(startPanel.transform, "Controls", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 70f), new Vector2(950f, 300f), 28, TextAnchor.MiddleCenter);
        controls.text = "TPS PROTOTYPE\n\nWASD - MOVE   |   MOUSE - LOOK\nLEFT CLICK - FIRE   |   R - RELOAD\n1 / 2 OR MOUSE SCROLL - CHANGE WEAPON\n\nCOLLECT THE KEYCARD THEN REACH THE GREEN EXIT";
        CreateButton(startPanel.transform, "START GAME", new Vector2(0f, -150f), StartGame);


        resultPanel = new GameObject("Result Panel", typeof(RectTransform), typeof(Image));
        resultPanel.transform.SetParent(canvas.transform, false);
        RectTransform panelRect = resultPanel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(560f, 300f);
        resultPanel.GetComponent<Image>().color = new Color(0.03f, 0.05f, 0.08f, 0.94f);
        resultText = CreateText(resultPanel.transform, "Result", new Vector2(0.5f, 0.75f), new Vector2(0.5f, 0.75f), Vector2.zero, new Vector2(500f, 135f), 32, TextAnchor.MiddleCenter);
        CreateButton(resultPanel.transform, "Play Again", new Vector2(0f, -75f), Restart);
        resultPanel.SetActive(false);
    }

    private Text CreateText(Transform parent, string objectName, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size, int fontSize, TextAnchor alignment)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform), typeof(Text));
        textObject.transform.SetParent(parent, false);

        
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.pivot = new Vector2(anchorMin.x, anchorMax.y);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        Text text = textObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.fontStyle = FontStyle.Bold;
        text.alignment = alignment;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private static void AddCrosshairBar(Transform parent, float width, float height, Color color)
    {
        Image bar = new GameObject("Bar", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        bar.transform.SetParent(parent, false);
        bar.rectTransform.anchoredPosition = Vector2.zero;
        bar.rectTransform.sizeDelta = new Vector2(width, height);
        bar.color = color;
        bar.raycastTarget = false;
    }

    private void CreateButton(Transform parent, string label, Vector2 position, Action onClick)
    {
        GameObject buttonObject = new GameObject(label + " Button", typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(240f, 58f);
        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color(0.12f, 0.56f, 0.78f, 1f);
        Button button = buttonObject.GetComponent<Button>();
        button.onClick.AddListener(() => onClick());
        Text text = CreateText(buttonObject.transform, "Label", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 22, TextAnchor.MiddleCenter);
        text.text = label;
    }

    private void Restart()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }
}






