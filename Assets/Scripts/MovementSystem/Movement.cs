using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class Movement : MonoBehaviour
{
    //Assignables #===============================#
    public float maxSlopeAngle = 35f;
    public float runSpeed = 6500f;
    public float walkSpeed = 1000f;
    public float crouchSpeed = 2000f;
    public float sensitivity = 11.0f;
    public Transform playerCam;
    public Transform orientation;
    public float maxSpeed = 7f;
    public float crouchMaxSpeed = 3f;
    public Camera camera;

    //Crouch & Slide
    public bool crouching;
    private bool isCrouched;
    private Vector3 playerScale;
    private Vector3 crouchPosition = new Vector3(0, 0.5f, 0);
    public float slideThreshold = 4.5f;
    public float slideExitSpeed = 1.8f;
    private float crouchLerpSpeed = 15f;

    //Privates
    private bool cancellingGrounded;
    private float desiredX;
    private float sensMultiplier = 1f;
    private float xRotation;

    //Recoil — written by WeaponRecoil each frame; added on top of mouse-driven angles in Look().
    [HideInInspector] public float recoilPitchOffset;
    [HideInInspector] public float recoilYawOffset;
    //Vault — written by Parkour while vaulting, zero otherwise; added in Look() like the recoil.
    [HideInInspector] public float vaultPitchOffset;
    [HideInInspector] public float vaultRollOffset;
    //Look lock — set by WeaponController while the attachment menu is open; Look() ignores mouse input.
    [HideInInspector] public bool lookInputLocked;
    private Vector3 direction;
    private bool isRunning;

    //Input
    private Rigidbody rb;
    private Parkour parkour;
    private MovementSystem movementSystem;
    public MovementSystem InputSystem => movementSystem;

    //Bools
    private bool sprintInputHeld;
    public bool isSprinting => sprintInputHeld && grounded && !isWallRunning && !isSliding && !crouching;
    public bool grounded;
    public bool isSliding;

    //Jumping
    public bool jumping;
    private bool readyToJump = true;
    public float jumpForce = 450f; //Wall-jump push off the wall (forward/side)
    public float jumpHeight = 1.65f;
    public float wallJumpHeight = 1f;

    public float gravity = 20f;
    public float fallGravityMultiplier = 1.5f;
    public float maxFallSpeed = 25f;
    private bool gravityEnabled = true;

    //Sliding
    public float slideForce = 400f;
    public float slideCounterMovement = 0.08f;
    private Vector3 normalVector = Vector3.up;
    private Vector3 wallNormalVector;
    private float counterMovement = 0.1f;
    private float threshold = 0.03f;

    //Wallrunning
    private float wallRunCameraTilt = 0f;
    public LayerMask whatIsWall;
    public float wallrunForce = 3500;
    public float maxWallSpeed = 7;
    public float wallrunVerticalDamping = 15f; //How fast vertical speed levels out on the wall (1/s)
    bool isWallRight, isWallLeft;
    public bool isWallRunning;
    public bool IsWallOnRight => isWallRight;
    private bool wallrunButtonHeld = false;
    public float maxWallRunCameraTilt = 15;
    [HideInInspector] public float lastWallJumpTime = -999f;

    //Animations
    public Animator animator;
    public bool allowRunAnimation = false;



    //Application methods #=======================#
    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        parkour = GetComponent<Parkour>();

        rb.useGravity = false;

        var col = GetComponent<Collider>();
        if (col != null)
        {
            col.sharedMaterial = new PhysicsMaterial("PlayerFrictionless")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum,
            };
        }

        movementSystem = new MovementSystem();
        movementSystem.Movement.Enable();

        //Jumping — vaults instead when facing a vaultable obstacle; suppressed when near a wall (Space used for wallrun there)
        movementSystem.Movement.Jump.performed += Jump;

        //Crouching & Sliding
        movementSystem.Movement.Crouch.performed += StartCrouch;
        movementSystem.Movement.Crouch.canceled += StopCrouch;

        //Wallrunning
        movementSystem.Movement.Wallrun.performed += ctx => wallrunButtonHeld = true;
        movementSystem.Movement.Wallrun.canceled += WallJump;

        //Sprinting
        movementSystem.Movement.Sprint.performed += context => sprintInputHeld = true;
        movementSystem.Movement.Sprint.canceled += context => sprintInputHeld = false;

        //Seed yaw accumulator from current camera rotation so spawn orientation is preserved.
        desiredX = playerCam.localRotation.eulerAngles.y;
    }

    void Start()
    {
        playerScale = transform.localScale;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        animator = GetComponent<Animator>();
    }

    // Update is called once per frame
    void Update()
    {
        Look();
        CheckForWall();

    }

    private void FixedUpdate()
    {
        if (!isWallRunning) Move();
        if ((isWallRight || isWallLeft) && wallrunButtonHeld) Wallrun();
        ApplyGravity();

        isRunning = rb.linearVelocity.magnitude > 0.5f;
        isCrouched = grounded && crouching;
        if (isSliding) isSliding = rb.linearVelocity.magnitude > Mathf.Max(slideExitSpeed, crouchMaxSpeed);

        AnimatePlayerScale();
    }


    //Ground Detection #==========================#
    private bool IsFloor(Vector3 v)
    {
        float angle = Vector3.Angle(Vector3.up, v);
        return angle < maxSlopeAngle;
    }


    private void OnCollisionStay(Collision other)
    {
        //Iterate through every collision in a physics update
        for (int i = 0; i < other.contactCount; i++)
        {
            Vector3 normal = other.contacts[i].normal;
            if (IsFloor(normal))
            {
                grounded = true;
                cancellingGrounded = false;
                normalVector = normal;
                ResetJump();
                CancelInvoke(nameof(StopGrounded));
            }
        }

        float delay = 3f;
        if (!cancellingGrounded)
        {
            cancellingGrounded = true;
            Invoke(nameof(StopGrounded), Time.deltaTime * delay);
        }
    }

    private void StopGrounded()
    {
        grounded = false;
    }


    //Gravity #===================================#
    private void ApplyGravity()
    {
        if (!gravityEnabled || rb.isKinematic) return;

        //Heavier gravity on the way down removes the floaty hang at the apex.
        float gravityScale = !grounded && rb.linearVelocity.y < 0f ? fallGravityMultiplier : 1f;
        rb.AddForce(Vector3.down * (gravity * gravityScale), ForceMode.Acceleration);

        //Cap fall speed so per-step travel stays under the capsule radius (Discrete collision).
        if (rb.linearVelocity.y < -maxFallSpeed)
            rb.linearVelocity = new Vector3(rb.linearVelocity.x, -maxFallSpeed, rb.linearVelocity.z);
    }


    //Movement Functions #========================#
    public void Move()
    {
        Vector2 inputVector = movementSystem.Movement.Walk.ReadValue<Vector2>();

        Vector2 mag = FindVelRelativeToLook();
        float xMag = mag.x, yMag = mag.y;

        CounterMovement(inputVector.x, inputVector.y, mag);

        // Determine speed and velocity cap based on state
        float activeSpeed;
        float activeMaxSpeed;
        if (isCrouched && !isSliding)
        {
            activeSpeed = crouchSpeed;
            activeMaxSpeed = crouchMaxSpeed;
        }
        else if (isSprinting && !isCrouched)
        {
            activeSpeed = runSpeed;
            activeMaxSpeed = maxSpeed;
        }
        else
        {
            activeSpeed = walkSpeed;
            activeMaxSpeed = maxSpeed;
        }

        if (inputVector.x > 0 && xMag > activeMaxSpeed) inputVector.x = 0;
        if (inputVector.x < 0 && xMag < -activeMaxSpeed) inputVector.x = 0;
        if (inputVector.y > 0 && yMag > activeMaxSpeed) inputVector.y = 0;
        if (inputVector.y < 0 && yMag < -activeMaxSpeed) inputVector.y = 0;

        float multiplier = 1f;
        if (!grounded && !isWallRunning) multiplier = 0.1f;

        if (isSliding) return;

        direction = new Vector3(inputVector.x, 0, inputVector.y);
        direction = orientation.transform.TransformDirection(direction);
        rb.AddForce(direction * activeSpeed * Time.fixedDeltaTime * multiplier, ForceMode.Force);
    }

    private void CounterMovement(float x, float y, Vector2 mag)
    {
        if (!grounded || jumping) return;

        if (isSliding)
        {
            rb.AddForce(runSpeed * Time.fixedDeltaTime * -rb.linearVelocity.normalized * slideCounterMovement);
            return;
        }

        if (Math.Abs(mag.x) > threshold && Math.Abs(x) < 0.05f || (mag.x < -threshold && x > 0) || (mag.x > threshold && x < 0))
        {
            rb.AddForce(runSpeed * orientation.transform.right * Time.fixedDeltaTime * -mag.x * counterMovement);
        }
        if (Math.Abs(mag.y) > threshold && Math.Abs(y) < 0.05f || (mag.y < -threshold && y > 0) || (mag.y > threshold && y < 0))
        {
            rb.AddForce(runSpeed * orientation.transform.forward * Time.fixedDeltaTime * -mag.y * counterMovement);
        }

        //Limit diagonal running
        if (Mathf.Sqrt((Mathf.Pow(rb.linearVelocity.x, 2) + Mathf.Pow(rb.linearVelocity.z, 2))) > maxSpeed)
        {
            float fallspeed = rb.linearVelocity.y;
            Vector3 n = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).normalized * maxSpeed;
            rb.linearVelocity = new Vector3(n.x, fallspeed, n.z);
        }

    }

    public void Jump(InputAction.CallbackContext context)
    {
        bool canJump = grounded && readyToJump && !isWallRunning && !crouching && !rb.isKinematic;

        if (canJump && parkour != null && parkour.TryStartVault()) return;

        // Space also triggers wallrun — suppress jump when a wall is detected
        if (isWallRight || isWallLeft) return;

        if (canJump)
        {
            float jumpVelocity = Mathf.Sqrt(2f * gravity * jumpHeight);
            rb.linearVelocity = new Vector3(rb.linearVelocity.x, jumpVelocity, rb.linearVelocity.z);

            readyToJump = false;

            Invoke(nameof(ResetJump), 0.2f);
        }

    }


    private void ResetJump()
    {
        readyToJump = true;
    }


    public void StartCrouch(InputAction.CallbackContext context)
    {
        crouching = true;
        // Enter slide only when moving fast enough (sprint into crouch), otherwise crouch-walk
        isSliding = rb.linearVelocity.magnitude > slideThreshold && grounded;

        if (isSliding)
        {
            rb.AddForce(orientation.transform.forward * slideForce);
        }
    }

    public void StopCrouch(InputAction.CallbackContext context)
    {
        crouching = false;
    }

    private void AnimatePlayerScale()
    {
        Vector3 targetScale = crouching ? crouchPosition : playerScale;
        transform.localScale = Vector3.Lerp(transform.localScale, targetScale, crouchLerpSpeed * Time.fixedDeltaTime);
    }


    private void Look()
    {
        Vector2 mouseDelta = lookInputLocked ? Vector2.zero : movementSystem.Movement.MouseLook.ReadValue<Vector2>();
        float mouseX = mouseDelta.x * sensitivity * 0.01f * sensMultiplier;
        float mouseY = mouseDelta.y * sensitivity * 0.01f * sensMultiplier;

        //Accumulate mouse intent. Recoil rides on top via recoilPitchOffset / recoilYawOffset
        //so it can recover toward the player's intended aim without losing player input.
        desiredX += mouseX;
        xRotation -= mouseY;
        xRotation = Mathf.Clamp(xRotation, -90f, 65f);

        //Perform the rotations
        playerCam.transform.localRotation = Quaternion.Euler(xRotation + recoilPitchOffset + vaultPitchOffset, desiredX + recoilYawOffset, wallRunCameraTilt + vaultRollOffset);
        orientation.transform.localRotation = Quaternion.Euler(0, desiredX, 0);

        //Wallrunning camera tilt
        if (Math.Abs(wallRunCameraTilt) < maxWallRunCameraTilt && isWallRunning && isWallRight)
            wallRunCameraTilt += Time.deltaTime * maxWallRunCameraTilt * 5;
        if (Math.Abs(wallRunCameraTilt) < maxWallRunCameraTilt && isWallRunning && isWallLeft)
            wallRunCameraTilt -= Time.deltaTime * maxWallRunCameraTilt * 5;

        //Tilts camera back again
        if (wallRunCameraTilt > 0 && !isWallRight && !isWallLeft)
            wallRunCameraTilt -= Time.deltaTime * maxWallRunCameraTilt * 2;
        if (wallRunCameraTilt < 0 && !isWallRight && !isWallLeft)
            wallRunCameraTilt += Time.deltaTime * maxWallRunCameraTilt * 2;
    }

    public Vector2 FindVelRelativeToLook()
    {
        float lookAngle = orientation.transform.eulerAngles.y;
        float moveAngle = Mathf.Atan2(rb.linearVelocity.x, rb.linearVelocity.z) * Mathf.Rad2Deg;

        float u = Mathf.DeltaAngle(lookAngle, moveAngle);
        float v = 90 - u;

        float magnitude = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude;
        float yMag = magnitude * Mathf.Cos(u * Mathf.Deg2Rad);
        float xMag = magnitude * Mathf.Cos(v * Mathf.Deg2Rad);

        return new Vector2(xMag, yMag);
    }




    //Wallrunning component #========================================#
    private void Wallrun()
    {
        if (!grounded && !rb.isKinematic)
        {
            gravityEnabled = false;
            isWallRunning = true;

            Vector3 wallVel = rb.linearVelocity;
            wallVel.y *= Mathf.Exp(-wallrunVerticalDamping * Time.fixedDeltaTime);
            rb.linearVelocity = wallVel;

            if (new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude <= maxWallSpeed)
            {
                //Keep forward momentum along the wall
                Vector3 momentum = new Vector3(orientation.forward.x, 0, orientation.forward.z);
                rb.AddForce(momentum * wallrunForce * Time.fixedDeltaTime);

                if (isWallRight)
                    rb.AddForce(orientation.right * wallrunForce / 7 * Time.fixedDeltaTime);
                else
                    rb.AddForce(-orientation.right * wallrunForce / 7 * Time.fixedDeltaTime);
            }
        }
    }
    private void StopWallRun()
    {
        isWallRunning = false;
        gravityEnabled = true;
    }
    private void CheckForWall()
    {
        isWallRight = Physics.Raycast(transform.position, orientation.right, 1f, whatIsWall);
        isWallLeft = Physics.Raycast(transform.position, -orientation.right, 1f, whatIsWall);

        if (!isWallLeft && !isWallRight) StopWallRun();
    }

    private void WallJump(InputAction.CallbackContext context)
    {
        wallrunButtonHeld = false;

        if (isWallRunning)
        {
            StopWallRun(); // restores gravity immediately

            readyToJump = false;
            float wallJumpVelocity = Mathf.Sqrt(2f * gravity * wallJumpHeight);
            rb.linearVelocity = new Vector3(rb.linearVelocity.x, Mathf.Max(rb.linearVelocity.y, wallJumpVelocity), rb.linearVelocity.z);

            //Leap forwards when jumping off a wall
            rb.AddForce(orientation.forward * (jumpForce * 0.8f) * Time.fixedDeltaTime, ForceMode.Impulse);

            if (isWallLeft)
            {
                rb.AddForce(orientation.right * (jumpForce * 0.4f) * Time.fixedDeltaTime, ForceMode.Impulse);
            }
            else
            {
                rb.AddForce(-orientation.right * (jumpForce * 0.4f) * Time.fixedDeltaTime, ForceMode.Impulse);
            }

            lastWallJumpTime = Time.time;
        }
    }
}
