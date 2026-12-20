using System.Collections;
using UnityEngine;
using Doodle.Core;

namespace Doodle.Characters
{
    /// <summary>
    /// Procedural gait bob, limb swing, acceleration lean, secondary tail/crest lag,
    /// idle breathing, and squash-and-stretch action pops.
    /// </summary>
    public class ProceduralMotion : MonoBehaviour
    {
        [Header("Body Parts")]
        public Transform bodyRoot;
        public Transform head;
        public Transform leftLeg;
        public Transform rightLeg;
        public Transform leftArm;
        public Transform rightArm;
        public Transform tailOrCrest;

        [Header("Motion Tuning")]
        public float maxSpeed = 4.6f;
        public float stepFrequency = 2.6f;
        public float bobAmplitude = 0.085f;
        public float rollAmplitude = 3.2f;
        public float limbSwingAngle = 28f;
        public float leanAngle = 8f;
        public float idleBreathFreq = 0.65f;
        public float idleBreathAmp = 0.025f;

        private Vector3 _bodyBaseLocalPos;
        private Vector3 _bodyBaseLocalScale = Vector3.one;
        private Quaternion _bodyBaseLocalRot = Quaternion.identity;
        private Quaternion _headBaseLocalRot = Quaternion.identity;
        private Quaternion _tailBaseLocalRot = Quaternion.identity;

        private float _gaitBlend;
        private float _phase;
        private float _smoothedSpeed;
        private float _prevSpeed;
        private float _currentLean;
        private float _secondaryLag;
        private Vector3 _squashScale = Vector3.one;
        private Coroutine _squashRoutine;

        private void Awake()
        {
            if (bodyRoot != null)
            {
                _bodyBaseLocalPos = bodyRoot.localPosition;
                _bodyBaseLocalScale = bodyRoot.localScale;
                _bodyBaseLocalRot = bodyRoot.localRotation;
            }
            if (head != null) _headBaseLocalRot = head.localRotation;
            if (tailOrCrest != null) _tailBaseLocalRot = tailOrCrest.localRotation;
        }

        public void TickMotion(float horizontalSpeed, float angularYawVel, float dt)
        {
            if (bodyRoot == null || dt <= 0f) return;

            float speedN = Mathf.Clamp01(horizontalSpeed / Mathf.Max(0.1f, maxSpeed));
            _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, speedN, 1f - Mathf.Exp(-10f * dt));

            float targetBlend = speedN > 0.06f ? 1f : 0f;
            float blendRate = targetBlend > _gaitBlend ? 9f : 3.6f; // ~0.3s smooth settle into idle
            _gaitBlend = Mathf.MoveTowards(_gaitBlend, targetBlend, blendRate * dt);

            _phase += dt * stepFrequency * Mathf.Lerp(0.45f, 1.15f, _smoothedSpeed) * Mathf.PI * 2f;

            // Idle breathing (never statuary)
            float idleSin = Mathf.Sin(Time.time * idleBreathFreq * Mathf.PI * 2f);
            float idleY = idleSin * idleBreathAmp;
            float idleBreathScale = 1f + idleSin * 0.02f;

            // Gait bob + side roll
            float gaitY = Mathf.Abs(Mathf.Sin(_phase)) * bobAmplitude * _smoothedSpeed * _gaitBlend;
            float roll = Mathf.Sin(_phase) * rollAmplitude * _smoothedSpeed * _gaitBlend;

            // Accel lean + turn bank
            float accel = (_smoothedSpeed - _prevSpeed) / Mathf.Max(0.001f, dt);
            _prevSpeed = _smoothedSpeed;
            float targetLean = Mathf.Clamp(_smoothedSpeed * leanAngle + accel * 2.5f, -4f, leanAngle * 1.4f);
            _currentLean = Mathf.Lerp(_currentLean, targetLean, 1f - Mathf.Exp(-8f * dt));
            float bank = Mathf.Clamp(-angularYawVel * 0.04f, -6f, 6f);

            bodyRoot.localPosition = _bodyBaseLocalPos + new Vector3(0f, idleY * (1f - _gaitBlend * 0.6f) + gaitY, 0f);
            bodyRoot.localRotation = _bodyBaseLocalRot * Quaternion.Euler(_currentLean * _gaitBlend, 0f, roll + bank);
            bodyRoot.localScale = new Vector3(
                _bodyBaseLocalScale.x * _squashScale.x,
                _bodyBaseLocalScale.y * _squashScale.y * idleBreathScale,
                _bodyBaseLocalScale.z * _squashScale.z);

            // Alternating limb swing
            float swing = Mathf.Sin(_phase) * limbSwingAngle * _smoothedSpeed * _gaitBlend;
            if (leftLeg != null) leftLeg.localRotation = Quaternion.Euler(swing, 0f, 0f);
            if (rightLeg != null) rightLeg.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            if (leftArm != null) leftArm.localRotation = Quaternion.Euler(-swing * 0.7f, 0f, 8f);
            if (rightArm != null) rightArm.localRotation = Quaternion.Euler(swing * 0.7f, 0f, -8f);

            // Secondary motion lag on tail/crest
            float targetLag = Mathf.Sin(_phase - 0.55f) * 14f * _gaitBlend + Mathf.Sin(Time.time * 1.9f) * 7f * (1f - _gaitBlend);
            _secondaryLag = Mathf.Lerp(_secondaryLag, targetLag, 1f - Mathf.Exp(-7f * dt));
            if (tailOrCrest != null)
            {
                tailOrCrest.localRotation = _tailBaseLocalRot * Quaternion.Euler(0f, _secondaryLag, _secondaryLag * 0.35f);
            }

            if (head != null)
            {
                float headNod = Mathf.Sin(_phase * 2f) * 2.5f * _gaitBlend + idleSin * 1.8f;
                head.localRotation = _headBaseLocalRot * Quaternion.Euler(headNod, Mathf.Clamp(angularYawVel * 0.08f, -18f, 18f), 0f);
            }
        }

        public void TriggerActionPop(float intensity = 1f)
        {
            if (_squashRoutine != null) StopCoroutine(_squashRoutine);
            _squashRoutine = StartCoroutine(ActionPopRoutine(intensity));
        }

        private IEnumerator ActionPopRoutine(float intensity)
        {
            float stretchY = 1f + 0.16f * intensity;
            float squashXZ = 1f - 0.08f * intensity;
            yield return Ease.Tween(0.11f, v =>
            {
                _squashScale = Vector3.Lerp(Vector3.one, new Vector3(squashXZ, stretchY, squashXZ), v);
            }, Ease.OutBack, unscaled: false);

            yield return Ease.Tween(0.14f, v =>
            {
                _squashScale = Vector3.Lerp(new Vector3(squashXZ, stretchY, squashXZ), Vector3.one, v);
            }, Ease.OutCubic, unscaled: false);

            _squashScale = Vector3.one;
            _squashRoutine = null;
        }
    }
}
