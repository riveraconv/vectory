namespace Vectory.Audio;

// Cómo suena un siniestro con los sonidos que ya hay (spec docs/naves-12-choques.md, 10.2): el golpe es el fuerte de su tipo, más
// lento y más alto, y cada caída, el aterrizaje fuerte
public static class WreckSound
{
	public const double HitRate = 0.86, HitVolume = 1.35;
	public const double LandingVolume = 0.9, RivalLandingVolume = 0.5;
}
