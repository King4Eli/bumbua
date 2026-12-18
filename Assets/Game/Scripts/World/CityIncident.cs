using System.Collections.Generic;
using UnityEngine;

namespace Bumbua
{
    /// <summary>A single active call. Actors keep fighting or rescuing when the player ignores it.</summary>
    internal sealed class CityIncident
    {
        public enum Kind { Robbery, Crash, Fire, Invasion, Villain }
        public Kind Type { get; }
        public bool UnderAttack => Type == Kind.Robbery || Type == Kind.Invasion || Type == Kind.Villain;
        public bool Helped { get; private set; }
        readonly CityDirector city;
        readonly Vector3 site;
        float start;
        public void Delay(float seconds) => start += seconds;
        readonly List<Hunter> attackers = new List<Hunter>(3);
        readonly List<VehicleController> wrecks = new List<VehicleController>(2);
        Hunter victim, responder;
        bool contributed, dispatched;
        float nextFx, nextHazard, rescueTime;
        int subdued;

        public Vector3 Target
        {
            get
            {
                foreach (var h in attackers)
                    if (h != null && !h.IsDown) return h.transform.position;
                return site;
            }
        }

        public string Objective => Type switch
        {
            Kind.Robbery => "Stop the robbery",
            Kind.Crash => "J / R3   Rescue driver",
            Kind.Fire => "J / R3   Put out fire",
            Kind.Invasion => "Repel the invasion",
            _ => "Stop the villain"
        };

        public CityIncident(CityDirector director, Kind kind, Vector3 point)
        {
            city = director;
            Type = kind;
            start = Time.time;
            site = point;

            if (kind == Kind.Crash)
            {
                if (city.Assets.carPrefab != null)
                {
                    float east = city.Layout.RoadCenter(0);
                    float dist = Mathf.Abs(Mathf.Repeat(site.x - east + city.Layout.Pitch * .5f, city.Layout.Pitch) - city.Layout.Pitch * .5f);
                    Vector3 road = dist < .1f ? Vector3.forward : Vector3.right;
                    CrashCar(road);
                    CrashCar(-road);
                    site += Vector3.Cross(road, Vector3.up) * 3.5f;
                }
            }

            if (kind == Kind.Crash || kind == Kind.Robbery || kind == Kind.Fire)
            {
                victim = city.Spawn(Duty.Bystander, site + (kind == Kind.Crash ? Vector3.zero : Vector3.right * 2));
                if (victim != null)
                {
                    victim.name = kind == Kind.Crash ? "Injured driver" : "Bystander";
                    if (kind == Kind.Crash) victim.GetComponent<ProceduralHumanAnimator>().seated = true;
                }
            }
            switch (kind)
            {
                case Kind.Invasion:
                    for (int i = -1; i <= 1; i++) Attack(Duty.Invader, Vector3.forward * (3 * i));
                    break;
                case Kind.Robbery:
                    Attack(Duty.Robber, Vector3.forward * 1.8f);
                    Attack(Duty.Robber, Vector3.back * 1.8f);
                    break;
                case Kind.Villain:
                    Attack(Duty.Villain, Vector3.zero);
                    break;
            }
            if (kind == Kind.Fire) Fx.Decal(DecalKind.Scorch, site, Vector3.up, 4f);
            Hud.Toast("City alert    " + Objective);
        }

        void CrashCar(Vector3 direction)
        {
            var paints = city.Assets.carPaints;
            var paint = paints != null && paints.Length > 0 ? paints[Random.Range(0, paints.Length)] : null;
            var at = site - direction * 5f + Vector3.up * .08f;
            if (Physics.CheckBox(at + Vector3.up, new Vector3(1f, .75f, 2.4f), Quaternion.LookRotation(direction),
                Layers.MaskSolid, QueryTriggerInteraction.Ignore)) return;
            var car = VehicleController.Create(city.Assets.carPrefab, paint, at, Quaternion.LookRotation(direction));
            car.TakeDamage(465f, Team.Civilian);
            car.Body.linearVelocity = direction * 9f;
            wrecks.Add(car);
        }

        void Attack(Duty role, Vector3 offset)
        {
            var h = city.Spawn(role, site + offset, role == Duty.Robber ? 1 : 3);
            if (h == null) return;
            h.Health.Damaged += OnAttack;
            attackers.Add(h);
        }

        void OnAttack(DamageInfo hit)
        {
            if (hit.source == null) return;
            if (hit.sourceTeam == Team.Player || city.IsPartner(hit.source.GetComponent<Health>())) contributed = true;
        }

        bool CanHelp()
        {
            var p = city.Player.transform.position;
            return (site - p).sqrMagnitude <= 25f &&
                !Physics.Linecast(p + Vector3.up, site + Vector3.up, Layers.MaskWorld, QueryTriggerInteraction.Ignore);
        }

        public bool Help()
        {
            if (!CanHelp() || UnderAttack || (victim != null && victim.IsDown)) return false;
            Helped = true;
            return true;
        }

        public bool Tick()
        {
            float age = Time.time - start;
            if (age >= 100 || city.Sandbox || (city.Player.transform.position - site).sqrMagnitude > 490f * 490f)
                return true;
            if (!dispatched && age >= 12)
            {
                dispatched = true;
                responder = city.Dispatch(UnderAttack ? Duty.Police : Type == Kind.Fire ? Duty.Firefighter : Duty.Medic, site, 2);
            }
            if (Time.time >= nextFx)
            {
                nextFx = Time.time + .12f;
                Effects();
            }
            if (victim != null && victim.IsDown)
            {
                Hud.Toast("Emergency failed   /   Civilian lost");
                return true;
            }

            if (UnderAttack)
            {
                // Once the hostage countdown runs out, robbers will open fire if no defenders have arrived.
                if (Type == Kind.Robbery && age > 32 && victim != null)
                    foreach (var h in attackers) if (h != null && !h.IsDown) h.Victim = victim.Health;
                bool active = false;
                foreach (var h in attackers)
                {
                    if (h == null || h.IsDown) continue;
                    if (h.Stunned && (h.transform.position - city.Player.transform.position).sqrMagnitude < 64)
                    {
                        h.Health.Damaged -= OnAttack;
                        Object.Destroy(h.gameObject);
                        subdued++;
                        contributed = true;
                        continue;
                    }
                    active = true;
                }
                if (active) return false;
                Helped = contributed && !city.Player.Dead;
            }
            else
            {
                if (Type == Kind.Fire && Time.time >= nextHazard)
                {
                    nextHazard = Time.time + 1;
                    for (int i = Health.All.Count - 1; i >= 0; i--)
                    {
                        var h = Health.All[i];
                        if (h != null && !h.Dead && (h.transform.position - site).sqrMagnitude < 2.8f)
                            h.Damage(new DamageInfo { point = h.transform.position + Vector3.up, amount = 8, sourceTeam = Team.Civilian });
                    }
                }
                if (responder != null && !responder.IsDown && (responder.transform.position - site).sqrMagnitude < 20)
                {
                    rescueTime += Time.deltaTime;
                    if (Type == Kind.Fire)
                        BeamFx.Draw(responder.transform.position + Vector3.up, site + Vector3.up * .6f, .12f, Color.cyan, false);
                }
                if (!Helped && rescueTime < 8f) return false;
            }
            Hud.Toast(Helped ? subdued > 0 ? "Threats subdued" : "Emergency resolved" : "Responders cleared the scene");
            return true;
        }

        void Effects()
        {
            if (Type == Kind.Fire)
            {
                var p = site + Vector3.Scale(Random.insideUnitSphere, new Vector3(1.6f, 0, 1.6f));
                Fx.Emit(FxKind.Fire, p, Vector3.up * 3.5f, 1.2f, 1.1f, 2f, new Color(8f, 3f, .8f), new Color(1f, .14f, .05f));
                Fx.Emit(FxKind.Smoke, p + Vector3.up, Vector3.up * 3, 4f, 1.3f, 4.5f, Color.gray, Color.clear);
            }
            if (Type == Kind.Invasion)
            {
                var p = site + Vector3.up * 10 + Random.insideUnitSphere;
                Fx.Emit(FxKind.Flash, p, Vector3.zero, .5f, 4f, 7f, new Color(1.5f, .2f, 6), Color.clear);
                BeamFx.Lightning(p, site + Vector3.up, new Color(.45f, .14f, .95f));
            }
            if (!UnderAttack)
            {
                var p = site + Vector3.up * (3 + .2f * Mathf.Sin(Time.time * 4));
                BeamFx.Draw(p - Vector3.up * .5f, p + Vector3.up * .5f, .17f, Color.green * 4, true, .14f);
                BeamFx.Draw(p - Vector3.right * .5f, p + Vector3.right * .5f, .17f, Color.green * 4, true, .14f);
            }
        }

        public void Clear()
        {
            foreach (var h in attackers)
            {
                if (h == null) continue;
                h.Health.Damaged -= OnAttack;
                if (!h.IsDown) Object.Destroy(h.gameObject);
            }
            if (victim != null && !victim.IsDown) Object.Destroy(victim.gameObject);
            if (responder != null && !responder.IsDown) Object.Destroy(responder.gameObject);
            foreach (var car in wrecks)
                if (car != null && !car.PlayerControlled) Object.Destroy(car.gameObject);
        }
    }
}
