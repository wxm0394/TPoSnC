using Godot;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// First-person walkable player controller for the 3D port/harbor world.
/// Pure presentation: it only moves the body and camera; it never reads or
/// writes economic state (ARCHITECTURE.md §9).
/// Movement uses direct key checks so no project.godot input map is required.
/// </summary>
public partial class PlayerController3D : CharacterBody3D
{
    [Export] public float MoveSpeed = 4.0f;
    [Export] public float MouseSensitivity = 0.0025f;
    [Export] public float Gravity = 20.0f;
    [Export] public float EyeHeight = 1.6f;

    private Camera3D _camera = null!;
    private float _pitch = 0.0f;
    private bool _eWasDown;
    private bool _inputEnabled = true;

    public void SetInputEnabled(bool enabled) => _inputEnabled = enabled;

    public override void _Ready()
    {
        // Player body collision.
        var shape = new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.3f, Height = 1.8f },
            Position = new Vector3(0, 0.9f, 0),
        };
        AddChild(shape);

        // First-person camera.
        _camera = new Camera3D
        {
            Current = true,
            Fov = 70,
            Position = new Vector3(0, EyeHeight, 0),
        };
        AddChild(_camera);
    }

    /// <summary>Applies a mouse-look delta (from the host SubViewportContainer drag).</summary>
    public void AddLookDelta(Vector2 delta)
    {
        RotateY(-delta.X * MouseSensitivity);
        _pitch = Mathf.Clamp(_pitch - delta.Y * MouseSensitivity, -1.4f, 1.4f);
        _camera.Rotation = new Vector3(_pitch, 0, 0);
    }

    /// <summary>
    /// Casts a ray from the camera centre and triggers the first Interactable3D
    /// it hits (if any). Called when the player presses E.
    /// </summary>
    public void TryInteract()
    {
        var from = _camera.GlobalPosition;
        var to = from - _camera.GlobalTransform.Basis.Z * 6.0f;
        var space = GetWorld3D().DirectSpaceState;
        var query = PhysicsRayQueryParameters3D.Create(from, to);
        query.CollideWithAreas = true;
        query.CollideWithBodies = false;
        var result = space.IntersectRay(query);
        if (result.Count > 0 && result["collider"].As<Node>() is Interactable3D interactable)
        {
            interactable.Interact();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float d = (float)delta;

        if (!IsOnFloor())
        {
            Velocity = new Vector3(Velocity.X, Velocity.Y - Gravity * d, Velocity.Z);
        }

        if (_inputEnabled)
        {
            // E-key interaction trigger (edge triggered).
            bool eIsDown = Input.IsKeyPressed(Key.E);
            if (eIsDown && !_eWasDown)
            {
                TryInteract();
            }
            _eWasDown = eIsDown;

            // Direct key checks (WASD).
            float forward = (Input.IsKeyPressed(Key.W) ? 1 : 0) - (Input.IsKeyPressed(Key.S) ? 1 : 0);
            float strafe = (Input.IsKeyPressed(Key.D) ? 1 : 0) - (Input.IsKeyPressed(Key.A) ? 1 : 0);

            var dir = (Transform.Basis * new Vector3(strafe, 0, -forward)).Normalized();
            var vel = Velocity;
            vel.X = dir.X * MoveSpeed;
            vel.Z = dir.Z * MoveSpeed;
            Velocity = vel;
        }
        else
        {
            Velocity = Vector3.Zero;
        }

        MoveAndSlide();
    }
}
