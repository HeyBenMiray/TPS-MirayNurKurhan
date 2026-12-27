using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.InputSystem;

public class WeaponChange : MonoBehaviour
{
    [SerializeField] private Transform[] weaponTransforms;
    [SerializeField] private Transform pistol;
    [SerializeField] private Transform rifle;
    [Header("Stored weapons")]
    [SerializeField] private Transform revolver;
    [SerializeField] private Transform shotgun;
    [SerializeField] private Transform sniperRifle;

    [Header("Left hand IK")]
    [SerializeField] private Transform leftHand_IK_Target;
    [SerializeField] private float rigWeightIncreaseRate;
    private Animator anim;
    private Rig rig;
    private bool isRigWeightIncreasing;
    private InputAction scrollAction, pistolAction, rifleAction, reloadAction;
    private bool scrollRequested;
    private float nextScrollTime;

    private void OnDestroy()
    {
        if (scrollAction != null) scrollAction.performed -= OnScroll;
    }

    private void OnScroll(InputAction.CallbackContext context)
    {
        if (Time.timeScale > 0f && Mathf.Abs(context.ReadValue<float>()) > 0.01f &&
            Time.unscaledTime >= nextScrollTime)
            scrollRequested = true;
    }

    public Transform CurrentWeaponTransform { get; private set; }
    public bool IsRifle => rifle != null && CurrentWeaponTransform == rifle;
    public string CurrentWeaponName => IsRifle ? "RIFLE" : "PISTOL";

    private void Start()
    {
        var actions = GetComponent<Player>().playerControls;
        scrollAction = actions.FindAction("Character/SwitchWeapon", true);
        pistolAction = actions.FindAction("Character/EquipPistol", true);
        rifleAction = actions.FindAction("Character/EquipRifle", true);
        reloadAction = actions.FindAction("Character/Reload", true);
        scrollAction.performed += OnScroll;
        anim = GetComponentInChildren<Animator>();
        rig = GetComponentInChildren<Rig>();
        foreach (Transform item in weaponTransforms)
            if (item != null) item.gameObject.SetActive(false);
        if (revolver != null) revolver.gameObject.SetActive(false);
        if (shotgun != null) shotgun.gameObject.SetActive(false);
        if (sniperRifle != null) sniperRifle.gameObject.SetActive(false);
        Equip(false);
    }

    private void Update()
    {
        if (Time.timeScale <= 0f) return;
        if (pistolAction.WasPressedThisFrame()) Equip(false);
        else if (rifleAction.WasPressedThisFrame()) Equip(true);
        else if (scrollRequested)
        {
            Equip(!IsRifle);
            nextScrollTime = Time.unscaledTime + 0.18f;
        }
        scrollRequested = false;

        if (reloadAction.WasPressedThisFrame())
        {
            if (anim != null) anim.SetTrigger("Reload");
            if (rig != null) rig.weight = 0.15f;
        }

        if (isRigWeightIncreasing && rig != null)
        {
            rig.weight = Mathf.MoveTowards(rig.weight, 1f, rigWeightIncreaseRate * Time.deltaTime);
            isRigWeightIncreasing = rig.weight < 1f;
        }
    }

    public void ReturnRigWeightToOne() => isRigWeightIncreasing = true;

    private void Equip(bool useRifle)
    {
        Transform next = useRifle ? rifle : pistol;
        if (next == null || next == CurrentWeaponTransform) return;
        if (CurrentWeaponTransform != null) CurrentWeaponTransform.gameObject.SetActive(false);
        CurrentWeaponTransform = next;
        next.gameObject.SetActive(true);

        LeftHandTransform grip = next.GetComponentInChildren<LeftHandTransform>();
        if (grip != null && leftHand_IK_Target != null)
            leftHand_IK_Target.SetLocalPositionAndRotation(grip.transform.localPosition, grip.transform.localRotation);

        if (anim != null)
            for (int i = 1; i < anim.layerCount; i++)
                anim.SetLayerWeight(i, i == 1 ? 1f : 0f);
    }
}


