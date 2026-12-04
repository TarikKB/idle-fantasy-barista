using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

public class MilkParticleScript : MonoBehaviour
{

    // [SerializeField] private float speed = 5f;
    [SerializeField] GameObject milkParticlePrefab;
    private Vector2 milkParticleSpawnPoint;
    [SerializeField] private InputAction inputAction;
    [SerializeField] private CircleCollider2D coffeeLimitCollider;
    private bool isHeld = false;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        inputAction.Enable();
        inputAction.performed += ctx => isHeld = true;
        inputAction.canceled += ctx => isHeld = false;
    }

    // Update is called once per frame
    void FixedUpdate()
    {
        if (isHeld)
        {
            milkParticleSpawnPoint = Mouse.current.position.ReadValue();
            milkParticleSpawnPoint = Camera.main.ScreenToWorldPoint(milkParticleSpawnPoint);
            SpawnMilkParticle(milkParticleSpawnPoint);
        }
    }

    private void SpawnMilkParticle(Vector2 spawnPoint)
    {
        print("Spawned milk particle at: " + spawnPoint);
        GameObject milkParticle = Instantiate(milkParticlePrefab, spawnPoint, Quaternion.identity);
        milkParticle.transform.SetParent(this.transform);
        milkParticle.transform.localScale = new Vector3(1f, 1f, 1f);
        milkParticle.transform.Rotate(-90f, 0f, 0f);
        milkParticle.GetComponent<ParticleSystem>().trigger.SetCollider(0, coffeeLimitCollider);
        // Rigidbody2D rb = milkParticle.GetComponent<Rigidbody2D>();
        // rb.velocity = transform.right * speed;
    }
}
