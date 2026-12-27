using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovement : MonoBehaviour
{
     [Header("Controllers")]
     private InputAction moveAction, runAction;
     private CharacterController characterController;
     private Player player;

     private Animator animator;

     [Header("Input Parameter")]
     public Vector2 moveInput;

     [Header("Movement Parameters")]
     public Vector3 movementDirection;
     private float speed;
     [SerializeField] float walkSpeed = 1f;
     [SerializeField] float runSpeed = 4f;
     [SerializeField] float gravityScale = -9.81f;
     private float verticalVelocity;
     private bool isRunning;
     private SimpleTPSCamera orbit;

     [Header("Aim Parameters")]
     public Vector3 lookDirection;
     [SerializeField] LayerMask aimLayerMask;
     [SerializeField] Transform aimTarget;
     public Transform AimTarget => aimTarget;


     private void Start()
     {
        characterController = GetComponent<CharacterController>();
        animator = GetComponentInChildren<Animator>();
        player = GetComponent<Player>();

        speed = walkSpeed;

        orbit = Camera.main != null ? Camera.main.GetComponent<SimpleTPSCamera>() : null;
        moveAction = player.playerControls.FindAction("Character/Move", true);
        runAction = player.playerControls.FindAction("Character/Run", true);
     }

     private void Update()
     {
        if (Time.timeScale <= 0f) return;
        moveInput = moveAction.ReadValue<Vector2>();
        isRunning = runAction.IsPressed();
        speed = isRunning ? runSpeed : walkSpeed;
        AimToMouse();
        ApplyMove();
        AnimatorControllers();
     }

     private void AnimatorControllers()
     {
         if (animator == null) return;
         Vector3 animationMove = Vector3.ClampMagnitude(movementDirection / Mathf.Max(speed, .01f), 1f);
         float xFactor = Vector3.Dot(animationMove, transform.right);
         
         float zFactor = Vector3.Dot(animationMove,transform.forward);
         

         animator.SetFloat("xFactor",xFactor,.1f, Time.deltaTime);
         animator.SetFloat("zFactor",zFactor,.1f, Time.deltaTime);

         bool playRunAnimation = isRunning && movementDirection.sqrMagnitude > .01f;
         
         animator.SetBool("isRunning",playRunAnimation);
     }

     private void ApplyMove()
     {
        if (characterController == null) return;

        Vector3 right = orbit != null ? orbit.PlanarRight : transform.right;
        Vector3 forward = orbit != null ? orbit.PlanarForward : transform.forward;
        Vector3 horizontalDirection = right * moveInput.x + forward * moveInput.y;
        horizontalDirection.y = 0f;
        horizontalDirection = Vector3.ClampMagnitude(horizontalDirection, 1f);
        movementDirection = horizontalDirection * speed;

        ApplyGravity();
        movementDirection.y = verticalVelocity;
        Vector3 previousPosition = transform.position;
        characterController.Move(movementDirection * Time.deltaTime);
        Vector3 actual = (transform.position - previousPosition) / Mathf.Max(Time.deltaTime, .0001f);
        actual.y = 0f;
        movementDirection = actual;
     }

     private void ApplyGravity()
     {
        if(characterController.isGrounded == false)
        {
           verticalVelocity -= Mathf.Abs(gravityScale) * Time.deltaTime;
        }
        else
        {
            verticalVelocity = -1f;
        }
     }

     private void AimToMouse()
     {
        Camera camera = Camera.main;
        if (camera == null || !TryGetAimPoint(out Vector3 point)) return;
        Ray ray = SimpleTPSCamera.AimRay(camera);
        Vector3 facing = Vector3.ProjectOnPlane(ray.direction, Vector3.up);
        if (facing.sqrMagnitude < .001f)
            facing = orbit != null ? orbit.PlanarForward : transform.forward;
        facing.Normalize();
        // Near-wall ray hits must not steer the movement or flip the character.
        // Body yaw follows the camera; exact hit point is still used for shooting.
        lookDirection = facing;
        transform.rotation = Quaternion.RotateTowards(transform.rotation,
            Quaternion.LookRotation(facing, Vector3.up), 900f * Time.deltaTime);
        if (aimTarget != null)
        {
            Vector3 fromBody = point - transform.position;
            float ahead = Vector3.Dot(fromBody, facing);
            aimTarget.position = ahead >= 1.6f ? point :
                camera.transform.position + ray.direction * Mathf.Max(3.5f, 1.6f - ahead + Vector3.Distance(camera.transform.position, transform.position));
        }
     }

     private readonly RaycastHit[] aimHits = new RaycastHit[32];

     public bool TryGetAimPoint(out Vector3 point)
     {
        point = default;
        Camera aimCamera = Camera.main;
        if (aimCamera == null) return false;

        Ray ray = SimpleTPSCamera.AimRay(aimCamera);
        float nearest = aimCamera.farClipPlane;
        int count = Physics.RaycastNonAlloc(ray, aimHits, nearest, aimLayerMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = aimHits[i];
            if (hit.distance >= nearest || hit.collider.transform.IsChildOf(transform)) continue;
            nearest = hit.distance;
        }

        // Use the actual height of small targets and a forward point when aiming at the sky.
        point = ray.GetPoint(nearest);
        return true;
     }
}

