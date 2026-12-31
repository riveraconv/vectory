using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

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

	// Todo el código del juego, en un hilo de fondo, una vez: lo que pide el primer golpe fuerte son unos 250 métodos (choque, daño,
	// efectos y sonido), y compilarlos en su frame son de 11 a 15 ms. extra: tipos genéricos con estructuras del juego, que no están en
	// la lista del ensamblado
	public static void PrepareAllInBackground(params Type[] extra)
	{
		if (Interlocked.Exchange(ref _started, 1) != 0)
			return;
		new Thread(() =>
		{
			try
			{
				foreach (Type type in typeof(JitWarmup).Assembly.GetTypes())
					if (!type.ContainsGenericParameters)
						PrepareQuietly(type);
				foreach (Type type in extra)
					PrepareQuietly(type);
			}
			catch (Exception)
			{
				// sin adelanto se juega igual; una excepción suelta en este hilo cerraría el juego
			}
		}) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "JitWarmup" }.Start();
	}

	private static int _started;

	// Es solo un adelanto: lo que no se pueda compilar así se compilará al llamarlo
	private static void PrepareQuietly(Type type)
	{
		RuntimeTypeHandle[] arguments = type.IsGenericType ? Array.ConvertAll(type.GetGenericArguments(), t => t.TypeHandle) : null;
		foreach (MethodBase method in Members(type))
		{
			if (method.IsAbstract || method.ContainsGenericParameters)
				continue;
			try
			{
				if (arguments == null)
					RuntimeHelpers.PrepareMethod(method.MethodHandle);
				else
					RuntimeHelpers.PrepareMethod(method.MethodHandle, arguments);
			}
			catch (Exception)
			{
			}
		}
	}

	private static MethodBase[] Members(Type type)
	{
		MethodInfo[] methods = type.GetMethods(Declared);
		ConstructorInfo[] constructors = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		var all = new MethodBase[methods.Length + constructors.Length];
		methods.CopyTo(all, 0);
		constructors.CopyTo(all, methods.Length);
		return all;
	}

	private static void Prepare(MethodInfo method)
	{
		if (!method.IsAbstract && !method.ContainsGenericParameters)
			RuntimeHelpers.PrepareMethod(method.MethodHandle);
	}
}
