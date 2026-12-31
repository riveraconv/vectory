using System;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Vectory.Core;

// Compila de antemano, al cargar, código que se usará de golpe a media carrera: la primera llamada a un método lo compila en
// ese frame, y muchas juntas dan un tirón. No ejecuta nada.
public static class JitWarmup
{
	private const BindingFlags Declared = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public
		| BindingFlags.NonPublic;

	// Todos los métodos de una clase
	public static void Prepare(Type type)
	{
		foreach (MethodInfo method in type.GetMethods(Declared))
			Prepare(method);
	}

	// Solo los que se llamen así
	public static void Prepare(Type type, params string[] names)
	{
		foreach (MethodInfo method in type.GetMethods(Declared))
			if (Array.IndexOf(names, method.Name) >= 0)
				Prepare(method);
	}

	private static void Prepare(MethodInfo method)
	{
		if (!method.IsAbstract && !method.ContainsGenericParameters)
			RuntimeHelpers.PrepareMethod(method.MethodHandle);
	}
}
