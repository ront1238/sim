using System;
using System.Collections.Generic;
using UnityEngine;

namespace ObstacleRace
{
    /// <summary>A level, Z-aligned ferry with two authored shore edges. Uses the same trajectory as physics.</summary>
    [RequireComponent(typeof(Oscillator), typeof(BoxCollider))]
    public sealed class FerryPlatform : MonoBehaviour
    {
        public float nearBank = 46f;
        public float farBank = 62f;

        internal static readonly List<FerryPlatform> Active = new List<FerryPlatform>();
        internal BoxCollider Deck { get; private set; }
        internal Vector3 Velocity => motion.StepVelocity;
        internal Bounds CurrentDeck => new Bounds(motion.PositionAtStepStart(0f) + centerOffset, size);
        internal Func<float, float> PredictDisplacement { get; private set; }

        Oscillator motion;
        Vector3 centerOffset, size;

        void Awake()
        {
            motion = GetComponent<Oscillator>();
            Deck = GetComponent<BoxCollider>();
            GetComponent<Rigidbody>().collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            PredictDisplacement = LongitudinalDisplacement;
            centerOffset = transform.TransformVector(Deck.center);
            size = Deck.bounds.size;
        }

        void OnEnable() => Active.Add(this);
        void OnDisable() => Active.Remove(this);

        float LongitudinalDisplacement(float secondsAhead) =>
            motion.PositionAtStepStart(secondsAhead).z - motion.PositionAtStepStart(0f).z;

        internal bool FitsLane(float x, float radius)
        {
            Bounds deck = CurrentDeck;
            return x - radius >= deck.min.x && x + radius <= deck.max.x;
        }
    }
}
