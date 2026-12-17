using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class CharacterBuilder : MonoBehaviour
{
    [SerializeField] private string modelPath = "Models/SpaceCowboy";

    void Awake()
    {
        GameObject prefab = Resources.Load<GameObject>(modelPath);
        GameObject model = null;
        if (prefab == null)
        {
            Debug.LogError($"Modell nicht gefunden: Resources/{modelPath}");
        }
        else
        {
            model = Instantiate(prefab, transform);
            model.name = "Model";
            model.AddComponent<CowboyAnimator>();
        }

        gameObject.AddComponent<PlayerStats>();
        var inventory = gameObject.AddComponent<Inventory>();
        if (model != null) Outfit.Attach(model, inventory, true);
        gameObject.AddComponent<PlayerInteraction>();
        gameObject.AddComponent<PlayerWeapon>();
        gameObject.AddComponent<GrenadeThrower>();

        gameObject.layer = 2; // Ignore Raycast, so the ground check never hits the player

        Rigidbody rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        rb.angularDrag = 10f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        CapsuleCollider col = gameObject.AddComponent<CapsuleCollider>();
        col.height = 1.8f;
        col.radius = 0.35f;
        col.center = new Vector3(0, 0.9f, 0);
        col.material = new PhysicMaterial("Player")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            frictionCombine = PhysicMaterialCombine.Minimum,
            bounceCombine = PhysicMaterialCombine.Minimum,
        };
    }
}
