using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(XRSimpleInteractable))]
[DisallowMultipleComponent]
public sealed class TheaterDoorPortal : MonoBehaviour
{
    [SerializeField] private string destinationScene;
    [SerializeField] private Transform arrival;

    private XRSimpleInteractable interactable;
    private Transform head;
    private static bool loading;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetLoading()
    {
        SceneManager.sceneLoaded -= PlacePlayerOnArrival;
        loading = false;
    }

    private void Awake() => interactable = GetComponent<XRSimpleInteractable>();

    private void OnEnable() => interactable.selectEntered.AddListener(OnSelected);

    private void OnDisable() => interactable.selectEntered.RemoveListener(OnSelected);

    private void Start()
    {
        var rig = FindAnyObjectByType<XROrigin>();
        if (rig && rig.Camera) head = rig.Camera.transform;
    }

    private void Update()
    {
        if (loading || !head) return;
        Vector3 viewer = transform.InverseTransformPoint(head.position);
        if (Mathf.Abs(viewer.x) < 1.04f && viewer.z >= -.25f && viewer.z <= .8f
            && viewer.y >= .2f && viewer.y <= 2.85f)
            Travel();
    }

    private void OnSelected(SelectEnterEventArgs args)
    {
        if (head && (head.position - (transform.position + Vector3.up * 1.4f)).sqrMagnitude <= 9f)
            Travel();
    }

    private void Travel()
    {
        if (loading || !Application.CanStreamedLevelBeLoaded(destinationScene)) return;

        loading = true;
        SceneManager.sceneLoaded += PlacePlayerOnArrival;
        if (SceneManager.LoadSceneAsync(destinationScene, LoadSceneMode.Single) == null)
        {
            SceneManager.sceneLoaded -= PlacePlayerOnArrival;
            loading = false;
        }
    }

    private static void PlacePlayerOnArrival(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= PlacePlayerOnArrival;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (!root.TryGetComponent<TheaterDoorPortal>(out var portal) || !portal.arrival) continue;
            var rig = FindAnyObjectByType<XROrigin>();
            if (rig)
            {
                var controller = rig.GetComponent<CharacterController>();
                bool restoreController = controller && controller.enabled;
                if (restoreController) controller.enabled = false;
                rig.transform.SetPositionAndRotation(portal.arrival.position, portal.arrival.rotation);
                if (rig.Camera)
                {
                    Vector3 horizontalHeadOffset = rig.Camera.transform.position - rig.transform.position;
                    horizontalHeadOffset.y = 0;
                    rig.transform.position -= horizontalHeadOffset;
                }
                if (restoreController) controller.enabled = true;
            }
            break;
        }
        loading = false;
    }
}
