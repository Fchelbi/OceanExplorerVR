using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Check for guide clicks before FishingController reads the legacy mouse button.
[DefaultExecutionOrder(-100)]
public sealed class FishingGuideBook : MonoBehaviour
{
    [System.Serializable]
    private struct Page
    {
        public string title;
        [TextArea(3, 8)] public string body;
    }

    [Header("Reading")]
    [SerializeField] private bool openOnStart = true;
    [SerializeField, Min(0f)] private float animationDuration = 0.24f;
    [SerializeField] private Page[] pages;

    [Header("Scene")]
    [Tooltip("Uses Main Camera if unassigned.")]
    [SerializeField] private Camera readerCamera;
    [Tooltip("Optional. Prevents a mouse press on the guide from also casting a line.")]
    [SerializeField] private FishingController mouseFishing;

    [Header("Book")]
    [SerializeField] private Transform book;
    [SerializeField] private Canvas pagesCanvas;
    [SerializeField] private TMP_Text title;
    [SerializeField] private TMP_Text body;
    [SerializeField] private TMP_Text pageNumber;
    [SerializeField] private Button previousButton;
    [SerializeField] private Button nextButton;
    [SerializeField] private Button closeButton;
    [SerializeField] private Canvas guideCanvas;
    [SerializeField] private Button guideButton;

    private Vector3 openScale;
    private int pageIndex;
    private bool isOpen;
    private bool restoreFishing;
    private Coroutine transition;

    private void Awake()
    {
        if (readerCamera == null)
            readerCamera = Camera.main;

        pagesCanvas.worldCamera = readerCamera;
        guideCanvas.worldCamera = readerCamera;
        openScale = book.localScale;
        isOpen = openOnStart;
        previousButton.onClick.AddListener(PreviousPage);
        nextButton.onClick.AddListener(NextPage);
        closeButton.onClick.AddListener(Close);
        guideButton.onClick.AddListener(Open);
    }

    private void OnEnable()
    {
        ShowPage(pageIndex);
        book.localScale = Vector3.zero;
        if (isOpen)
            Open();
        else
        {
            book.gameObject.SetActive(false);
            FaceReader(guideCanvas.transform);
            guideCanvas.gameObject.SetActive(true);
        }
    }

    private void OnDisable()
    {
        if (transition != null)
            StopCoroutine(transition);

        transition = null;
        RestoreFishing();
        book.gameObject.SetActive(false);
        book.localScale = openScale;
        guideCanvas.gameObject.SetActive(false);
    }

    private void PreviousPage() => ShowPage(pageIndex - 1);
    private void NextPage() => ShowPage(pageIndex + 1);

    private void ShowPage(int index)
    {
        if (pages == null || pages.Length == 0)
        {
            previousButton.interactable = nextButton.interactable = false;
            return;
        }

        pageIndex = Mathf.Clamp(index, 0, pages.Length - 1);
        title.text = pages[pageIndex].title;
        body.text = pages[pageIndex].body;
        pageNumber.SetText("{0}  /  {1}", pageIndex + 1, pages.Length);
        previousButton.interactable = pageIndex > 0;
        nextButton.interactable = pageIndex < pages.Length - 1;
    }

    private void FaceReader(Transform surface)
    {
        if (readerCamera == null)
            return;

        // World space UI faces local -Z. Keep the boat anchor fixed while reading.
        Vector3 forward = surface.position - readerCamera.transform.position;
        if (forward.sqrMagnitude > 0.0001f)
            surface.rotation = Quaternion.LookRotation(forward, Vector3.up);
    }

    public void Open()
    {
        FaceReader(book);
        SetOpen(true);
    }

    public void Close()
    {
        FaceReader(guideCanvas.transform);
        SetOpen(false);
    }

    private void SetOpen(bool open)
    {
        isOpen = open;
        if (transition != null)
            StopCoroutine(transition);

        guideCanvas.gameObject.SetActive(!open);
        book.gameObject.SetActive(true);
        transition = StartCoroutine(AnimateScale(open ? openScale : Vector3.zero));
    }

    private IEnumerator AnimateScale(Vector3 target)
    {
        Vector3 start = book.localScale;
        for (float elapsed = 0f; elapsed < animationDuration; elapsed += Time.unscaledDeltaTime)
        {
            float t = Mathf.SmoothStep(0f, 1f, elapsed / animationDuration);
            book.localScale = Vector3.LerpUnclamped(start, target, t);
            yield return null;
        }

        book.localScale = target;
        book.gameObject.SetActive(isOpen);
        transition = null;
    }

    private void Update()
    {
        if (!Input.GetMouseButtonDown(0) || mouseFishing == null || !mouseFishing.enabled)
            return;

        // UI clicks don't consume legacy Input. Both surfaces are visible while closing.
        if (MouseOver(pagesCanvas) || MouseOver(guideCanvas))
        {
            restoreFishing = true;
            mouseFishing.enabled = false;
        }
    }

    private bool MouseOver(Canvas canvas)
    {
        return canvas.isActiveAndEnabled && RectTransformUtility.RectangleContainsScreenPoint(
            (RectTransform)canvas.transform, Input.mousePosition, readerCamera);
    }

    private void LateUpdate() => RestoreFishing();

    private void RestoreFishing()
    {
        if (restoreFishing && mouseFishing != null)
            mouseFishing.enabled = true;

        restoreFishing = false;
    }
}
