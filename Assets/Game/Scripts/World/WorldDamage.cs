using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Bumbua
{
    /// <summary>Only objects marked during generation can collapse. Roads and usable interiors stay intact.</summary>
    public sealed class WorldDamage : MonoBehaviour
    {
        static readonly Collider[] Hits = new Collider[256];
        static readonly HashSet<WorldDamage> Processed = new HashSet<WorldDamage>();
        static readonly Queue<GameObject> Fragments = new Queue<GameObject>();
        const int FragmentLimit = 64;
        float integrity;

        internal static void Register(GameObject go, float strength)
        {
            go.isStatic = false;
            go.AddComponent<WorldDamage>().integrity = strength;
        }

        public static void Impact(Vector3 point, float radius, float force)
        {
            if (radius <= 0 || force <= 0) return;
            int count = Physics.OverlapSphereNonAlloc(point, radius, Hits, 1 << Layers.World, QueryTriggerInteraction.Ignore);
            Processed.Clear();
            for (int i = 0; i < count; i++)
            {
                var hit = Hits[i];
                Hits[i] = null;
                if (!hit.TryGetComponent(out WorldDamage structure) || structure.integrity <= 0 ||
                    !Processed.Add(structure)) continue;

                // Towers have separate colliders on each tier. Apply one hit at the nearest surface.
                Vector3 contact = hit.ClosestPoint(point);
                if (hit is BoxCollider)
                {
                    foreach (var col in structure.GetComponents<BoxCollider>())
                    {
                        Vector3 candidate = col.ClosestPoint(point);
                        if ((candidate - point).sqrMagnitude < (contact - point).sqrMagnitude) contact = candidate;
                    }
                }
                float damage = force * Mathf.Clamp01(1 - Vector3.Distance(point, contact) / radius);
                structure.integrity -= damage;
                if (structure.integrity <= 0) structure.Break(contact, force);
                else if (damage > 15) Fx.Impact(contact, (point - contact + Vector3.up * .01f).normalized, false);
            }
            Processed.Clear();
        }

        void Break(Vector3 point, float force)
        {
            foreach (var col in GetComponents<Collider>()) col.enabled = false;
            var mesh = GetComponent<MeshRenderer>();
            Bounds b = mesh.bounds;
            bool large = b.size.x > 6 && b.size.z > 6;
            int pieces = large ? 12 : 4;
            for (int i = 0; i < pieces; i++)
            {
                while (Fragments.Count >= FragmentLimit)
                {
                    var expired = Fragments.Dequeue();
                    if (expired != null) Destroy(expired);
                }
                var chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chunk.name = "Rubble";
                chunk.layer = Layers.Ragdoll;
                chunk.transform.SetPositionAndRotation(point + Random.insideUnitSphere * (large ? 3 : .65f) + Vector3.up, Random.rotation);
                chunk.transform.localScale = new Vector3(1, .5f, .75f) * Random.Range(.4f, 1f) * (large ? 1.5f : .35f);
                chunk.GetComponent<MeshRenderer>().sharedMaterial = mesh.sharedMaterial;
                var body = chunk.AddComponent<Rigidbody>();
                body.mass = large ? 12 : 1;
                body.linearVelocity = (Random.insideUnitSphere + Vector3.up) * Mathf.Clamp(force * .04f, 3, 14);
                body.angularVelocity = Random.onUnitSphere * 6;
                Fragments.Enqueue(chunk);
                Destroy(chunk, Random.Range(4f, 9f));
            }
            if (large) StartCoroutine(Collapse(b));
            else gameObject.SetActive(false);
        }

        IEnumerator Collapse(Bounds bounds)
        {
            float duration = Mathf.Clamp(Mathf.Sqrt(bounds.size.y * .14f), .75f, 4);
            Vector3 start = transform.position;
            float nextDust = 0;
            for (float elapsed = 0; elapsed < duration; elapsed += Time.deltaTime)
            {
                float t = elapsed / duration;
                transform.position = start - Vector3.up * ((bounds.size.y + 1) * t * t);
                if (elapsed >= nextDust)
                {
                    nextDust += .09f;
                    Vector3 p = new Vector3(Random.Range(bounds.min.x, bounds.max.x), bounds.min.y + .5f,
                        Random.Range(bounds.min.z, bounds.max.z));
                    Fx.Emit(FxKind.Dust, p, Random.insideUnitSphere * 3 + Vector3.up * 4, 3, 3, 14,
                        new Color(.54f, .47f, .4f, .78f), new Color(.4f, .38f, .35f, 0));
                }
                yield return null;
            }
            gameObject.SetActive(false);
        }
    }
}
