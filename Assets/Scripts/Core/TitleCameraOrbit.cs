using Unity.Cinemachine;
using UnityEngine;

namespace Doodle.Core
{
    /// <summary>
    /// Switches smoothly between the Title orbit CinemachineCamera and the Gameplay follow CinemachineCamera,
    /// and fires subtle Cinemachine impulses for joyful harvest moments.
    /// </summary>
    public class TitleCameraOrbit : MonoBehaviour
    {
        public CinemachineCamera titleCamera;
        public CinemachineCamera gameplayCamera;
        public CinemachineImpulseSource impulseSource;
        public Transform orbitPivot;
        public float orbitDegreesPerSecond = 5.2f;

        private GameState _currentState = GameState.Title;

        private void Update()
        {
            if (_currentState == GameState.Title && orbitPivot != null)
            {
                orbitPivot.Rotate(Vector3.up, orbitDegreesPerSecond * Time.unscaledDeltaTime, Space.World);
            }
        }

        public void ApplyState(GameState state)
        {
            _currentState = state;
            if (titleCamera != null)
            {
                titleCamera.Priority = state == GameState.Title ? 20 : 5;
            }
            if (gameplayCamera != null)
            {
                gameplayCamera.Priority = state == GameState.Title ? 5 : 20;
            }
        }

        public void TriggerImpulse(float force)
        {
            if (impulseSource != null)
            {
                impulseSource.GenerateImpulse(force);
            }
        }
    }
}
