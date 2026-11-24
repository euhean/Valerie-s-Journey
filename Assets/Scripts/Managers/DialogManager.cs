using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DialogManager : BaseManager
{
    [Header("UI References")]
    [SerializeField] private GameObject dialoguePanel;
    [SerializeField] private TextMeshProUGUI speakerText;
    [SerializeField] private TextMeshProUGUI dialogueText;
    [SerializeField] private Image portraitImage;

    [Header("Dialogue JSON")]
    [SerializeField] private TextAsset dialogueJSON;

    private DialogueNode[] dialogueNodes;
    private int currentNodeIndex = 0;
    private bool dialogueActive = false;
    private bool eventBound = false;

    #region Lifecycle Overrides
    public override void Configure(GameManager gm)
    {
        base.Configure(gm);
        Debug.Log("DialogManager: Configured.");
    }

    public override void Initialize()
    {
        LoadDialogueFromJSON();
        dialoguePanel.SetActive(false);
    }

    public override void BindEvents()
    {
        // No se suscribe aquí - espera a que el diálogo se active
    }

    // The scene's dialogue opens when the level starts.
    public override void StartRuntime()
    {
        if (dialogueNodes.Length > 0)
            ShowDialogueNode(0);
    }
    public override void StopRuntime() { }

    public override void UnbindEvents()
    {
        UnsubscribeFromInput();
    }

    #endregion

    #region Dialogue Methods
    private void LoadDialogueFromJSON()
    {
        if (dialogueJSON != null)
            dialogueNodes = JsonHelper.FromJson<DialogueNode>(dialogueJSON.text);
        else
        {
            Debug.LogError("No se asignó ningún JSON en el Inspector.");
            dialogueNodes = new DialogueNode[0];
        }
    }

    private void ShowDialogueNode(int index)
    {
        if (index < 0 || index >= dialogueNodes.Length) return;

        var node = dialogueNodes[index];
        dialoguePanel.SetActive(true);
        dialogueActive = true;
        gameManager.ChangeState(GameManager.GameState.Dialog); // pauses the fight while the dialogue is open

        // Suscribirse al input solo cuando el diálogo se activa
        SubscribeToInput();

        speakerText.text = node.speaker;
        dialogueText.text = node.text;

        if (!string.IsNullOrEmpty(node.portraitName))
        {
            Sprite sprite = Resources.Load<Sprite>("DialogCharacters/" + node.portraitName);
            portraitImage.sprite = sprite;
            portraitImage.gameObject.SetActive(sprite != null);
            if (sprite == null) Debug.LogWarning("No se encontró el sprite: " + node.portraitName);
        }
        else
        {
            portraitImage.gameObject.SetActive(false);
        }
    }

    private void SubscribeToInput()
    {
        if (eventBound) return;
        EventBus.Instance.Subscribe<SubmitPressedEvent>(OnSubmitPressed);
        eventBound = true;
    }

    private void UnsubscribeFromInput()
    {
        if (!eventBound) return;
        EventBus.Instance.Unsubscribe<SubmitPressedEvent>(OnSubmitPressed);
        eventBound = false;
    }

    private void OnSubmitPressed(SubmitPressedEvent _) => NextNode();

    public void NextNode()
    {
        if (!dialogueActive || dialogueNodes.Length == 0)
            return;

        currentNodeIndex++;

        if (currentNodeIndex < dialogueNodes.Length)
        {
            ShowDialogueNode(currentNodeIndex);
        }
        else
        {
            EndDialogue();
        }
    }

    private void EndDialogue()
    {
        UnsubscribeFromInput();
        dialoguePanel.SetActive(false);
        speakerText.text = "";
        dialogueText.text = "";
        portraitImage.gameObject.SetActive(false);
        dialogueActive = false;
        currentNodeIndex = 0;
        gameManager.ChangeState(GameManager.GameState.Gameplay);
    }
    #endregion

    #region DialogueNode Class
    [System.Serializable]
    private class DialogueNode
    {
        public string speaker;
        public string text;
        public string portraitName;
    }
    #endregion
}