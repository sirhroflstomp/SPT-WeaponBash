using System;
using EFT;
using UnityEngine;

namespace WeaponBash
{
    /// <summary>
    /// Moves the player for a charge and checks that it really happened. The game's controller is asked first. If it
    /// moves less than half of what was asked, the rest is applied to the player's position, after checking that
    /// nothing solid is in the way.
    /// </summary>
    internal static class ChargePush
    {
        private const float Radius = 0.3f, Low = 0.6f, High = 1.4f; // the body shape used for the wall check
        private static int _solid = -2;

        internal static bool Move(Player p, Vector3 dir, float distance, float dt)
        {
            var body = ((Component)p).transform;
            Vector3 before = body.position;
            bool asked = PlayerMotion.Move(p, dir * distance, dt);
            float moved = Mathf.Max(0f, Vector3.Dot(body.position - before, dir));
            if (moved >= distance * 0.5f) return true;

            try
            {
                float rest = Clear(body.position, dir, distance - moved);
                if (rest <= 0f) return asked; // against something solid
                body.position += dir * rest;
                return true;
            }
            catch (Exception e)
            {
                Il2Cpp.WarnOnce("Direct charge push failed", e);
                return asked;
            }
        }

        /// <summary>How much of the distance is free of walls, doors, props and people.</summary>
        private static float Clear(Vector3 feet, Vector3 dir, float wanted)
        {
            if (_solid == -2) _solid = LayerMask.GetMask("HighPolyCollider", "LowPolyCollider", "DoorLowPolyCollider", "Terrain", "Default");

            Vector3 low = feet + Vector3.up * Low, high = feet + Vector3.up * High;
            RaycastHit hit;
            if (Physics.CapsuleCast(low, high, Radius, dir, out hit, wanted, _solid, QueryTriggerInteraction.Ignore))
                wanted = Mathf.Max(0f, hit.distance - 0.02f);

            // A cast ignores what it starts inside, so the landing spot is checked too.
            Vector3 step = dir * wanted;
            return Physics.CheckCapsule(low + step, high + step, Radius, _solid, QueryTriggerInteraction.Ignore) ? 0f : wanted;
        }
    }
}
