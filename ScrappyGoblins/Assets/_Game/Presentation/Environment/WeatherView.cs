using System;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Environment
{
    /// <summary>
    /// Shows a level's weather: sand, rain or ash that grows over the match (4.5.12) and leans with the wind.
    /// Looks only: it stays off until a client shows a round, so a Dedicated Server never runs it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WeatherView : MonoBehaviour
    {
        /// <summary>Particles that fill the view. Vector3 values hold the light, medium and strong stage.</summary>
        [Serializable]
        public struct Layer
        {
            public ParticleSystem Particles;
            [Tooltip("Particles per second in 1000 square units.")]
            public Vector3 Density;
            [Tooltip("Sideways speed in the wind's direction, whatever its strength.")]
            public Vector3 Drift;
            [Tooltip("Extra sideways speed for each u/s² of wind.")]
            public float DriftPerWind;
            public float FallSpeed;
        }

        [SerializeField] private UnityEngine.Camera _camera;
        [Tooltip("Rounds in which the medium and the strong stage start (game-data-balance 4.6.10.1).")]
        [SerializeField] private Vector2Int _stageRounds = new Vector2Int(4, 8);
        [SerializeField] private Layer[] _layers = Array.Empty<Layer>();
        [Tooltip("Colours the far background. It lies behind the terrain, so goblins stay clear.")]
        [SerializeField] private SpriteRenderer _haze;
        [SerializeField] private Color[] _hazeColors = new Color[3];
        [Tooltip("Lightning in the strong stage; empty for none.")]
        [SerializeField] private SpriteRenderer _flash;
        [SerializeField, Range(0, 1)] private float _flashOpacity = 0.35f;
        [SerializeField] private Vector2 _flashPause = new Vector2(7, 13);
        [SerializeField, Min(0.1f)] private float _stageSeconds = 3;
        private float _targetStage;
        private float _targetWind;
        private float _targetSide = 1;
        private float _side = 1;
        private float _wind;
        private float _untilFlash;
        private float _flashLeft;

        public bool IsShowing { get; private set; }
        /// <summary>0 light, 1 medium, 2 strong; in between while it changes.</summary>
        public float Stage { get; private set; }

        private void Awake() => Hide();

        /// <summary>Takes the round and wind of the confirmed state. The first call sets them at once, later ones ease in.</summary>
        public void Show(int round, float wind)
        {
            _targetStage = round >= _stageRounds.y ? 2 : round >= _stageRounds.x ? 1 : 0;
            _targetWind = wind;
            if (wind != 0) _targetSide = Mathf.Sign(wind);
            if (IsShowing) return;
            IsShowing = true;
            Stage = _targetStage; _wind = _targetWind; _side = _targetSide;
            _untilFlash = _flashPause.x;
            if (_haze != null) _haze.enabled = true;
            Advance(0);
            foreach (Layer layer in _layers) layer.Particles.Play();
        }

        public void Hide()
        {
            IsShowing = false;
            foreach (Layer layer in _layers)
                if (layer.Particles != null) layer.Particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_haze != null) _haze.enabled = false;
            if (_flash != null) _flash.enabled = false;
        }

        private void LateUpdate() => Advance(Time.deltaTime); // After GameplayCameraRig has moved the camera.

        public void Advance(float seconds)
        {
            if (!IsShowing || _camera == null) return;
            Stage = Mathf.MoveTowards(Stage, _targetStage, seconds / _stageSeconds);
            _wind = Mathf.MoveTowards(_wind, _targetWind, 4 * seconds);
            _side = Mathf.MoveTowards(_side, _targetSide, 2 * seconds);

            Vector2 center = _camera.transform.position;
            float height = 2 * _camera.orthographicSize;
            var view = new Vector2(height * _camera.aspect, height);
            foreach (Layer layer in _layers) Fill(layer, center, view);
            if (_haze != null)
            {
                int from = Mathf.Min((int)Stage, 1);
                _haze.color = Color.Lerp(_hazeColors[from], _hazeColors[from + 1], Stage - from);
                Cover(_haze, center, view);
            }
            if (_flash != null) Lightning(seconds, center, view);
        }

        private void Fill(Layer layer, Vector2 center, Vector2 view)
        {
            var velocity = new Vector2(_side * At(layer.Drift) + _wind * layer.DriftPerWind, -layer.FallSpeed);
            ParticleSystem.MainModule main = layer.Particles.main;
            // Particles also start upwind of the view, so the edge they come from is not empty.
            Vector2 travel = velocity * main.startLifetime.constantMax;
            var area = new Vector2(view.x + Mathf.Abs(travel.x), view.y + Mathf.Abs(travel.y));
            layer.Particles.transform.position = center - travel * 0.5f;
            ParticleSystem.ShapeModule shape = layer.Particles.shape;
            shape.scale = new Vector3(area.x, area.y, 0);
            ParticleSystem.EmissionModule emission = layer.Particles.emission;
            emission.rateOverTime = At(layer.Density) * area.x * area.y / 1000;
            ParticleSystem.VelocityOverLifetimeModule motion = layer.Particles.velocityOverLifetime;
            motion.x = velocity.x;
            motion.y = velocity.y;
        }

        private void Lightning(float seconds, Vector2 center, Vector2 view)
        {
            const float length = 0.5f;
            _flashLeft = Mathf.Max(0, _flashLeft - seconds);
            if (Stage >= 2 && (_untilFlash -= seconds) <= 0)
            {
                _flashLeft = length;
                _untilFlash = UnityEngine.Random.Range(_flashPause.x, _flashPause.y); // Looks only, never gameplay.
            }
            _flash.enabled = _flashLeft > 0;
            if (!_flash.enabled) return;
            Color color = _flash.color;
            color.a = _flashOpacity * _flashLeft / length;
            _flash.color = color;
            Cover(_flash, center, view);
        }

        private float At(Vector3 stages)
            => Stage <= 1 ? Mathf.Lerp(stages.x, stages.y, Stage) : Mathf.Lerp(stages.y, stages.z, Stage - 1);

        private static void Cover(SpriteRenderer picture, Vector2 center, Vector2 view)
        {
            Vector2 size = picture.sprite.bounds.size;
            picture.transform.position = center;
            picture.transform.localScale = new Vector3((view.x + 2) / size.x, (view.y + 2) / size.y, 1);
        }
    }
}
