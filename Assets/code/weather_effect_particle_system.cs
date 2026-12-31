using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class weather_effect_particle_system : MonoBehaviour
{
    public weather_effect effect;
    public ParticleSystem particle_system;
    public AudioSource audio_source;

    const float COVERED_VOLUME_MULT = 0.35f;
    const float VOLUME_LERP_SPEED = 4f;

    float max_rate_over_time_mult;
    float max_volume;
    float cover_volume_mult = 1f;

    private void Start()
    {
        max_rate_over_time_mult = particle_system.emission.rateOverTimeMultiplier;
        max_volume = audio_source == null ? 0 : audio_source.volume;

        // Enable 3D world collision so rain/snow particles stop on building roofs
        var collision = particle_system.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.lifetimeLoss = 1f;
        collision.bounce = 0f;
        collision.dampen = 1f;
        collision.quality = ParticleSystemCollisionQuality.High;
        collision.enableDynamicColliders = true;
    }

    void Update()
    {
        var emission = particle_system.emission;
        emission.rateOverTimeMultiplier = effect.weight * max_rate_over_time_mult;

        if (audio_source != null)
        {
            // Gently muffle weather audio when the player is under a roof
            float target_mult = (player.current != null &&
                weather.spot_is_covered(player.current.transform.position))
                ? COVERED_VOLUME_MULT : 1f;
            cover_volume_mult = Mathf.Lerp(cover_volume_mult, target_mult, Time.deltaTime * VOLUME_LERP_SPEED);
            audio_source.volume = max_volume * effect.weight * cover_volume_mult;
        }
    }
}
