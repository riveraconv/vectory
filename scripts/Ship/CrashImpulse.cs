using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Ship;

// Un golpe medio o fuerte que cuenta, visto por la nave que lo recibe (spec docs/naves-12-choques.md, 3.1). Point: el punto de
// contacto (x a la derecha; f hacia el morro, m). Force: el impulso en los mismos ejes (m/s), con su rozamiento. Closing: la
// velocidad de choque (m/s). Front: cuánto de frente es contra el muro, de 0 a 1 (entre naves, 0)
public readonly record struct CrashImpulse(Vector2 Point, Vector2 Force, float Closing, ImpactLevel Level, float Front);
