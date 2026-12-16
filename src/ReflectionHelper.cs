using System;
using System.Collections.Generic;
using System.Reflection;

namespace RepoPotatoMode
{
    /// <summary>
    /// Resolucao tardia e segura de tipos opcionais (PPv2, URP, classes internas do jogo).
    /// Nenhuma DLL opcional e referenciada em tempo de compilacao.
    /// </summary>
    internal static class ReflectionHelper
    {
        private static readonly Dictionary<string, Type> TypeCache = new Dictionary<string, Type>(StringComparer.Ordinal);

        public static Type FindType(string fullName, params string[] preferredAssemblies)
        {
            if (string.IsNullOrEmpty(fullName))
            {
                return null;
            }

            string key = fullName + "|" + string.Join(",", preferredAssemblies ?? Array.Empty<string>());
            if (TypeCache.TryGetValue(key, out Type cached))
            {
                return cached;
            }

            Type result = null;

            if (preferredAssemblies != null)
            {
                foreach (string assemblyName in preferredAssemblies)
                {
                    if (string.IsNullOrEmpty(assemblyName))
                    {
                        continue;
                    }

                    try
                    {
                        Assembly assembly = Assembly.Load(assemblyName);
                        result = assembly?.GetType(fullName, false);
                        if (result != null)
                        {
                            break;
                        }
                    }
                    catch
                    {
                        // Assembly opcional ausente: segue para a proxima tentativa.
                    }
                }
            }

            if (result == null)
            {
                try
                {
                    result = Type.GetType(fullName, false);
                }
                catch
                {
                    // Ignorado: tipo opcional.
                }
            }

            if (result == null)
            {
                try
                {
                    foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        try
                        {
                            result = assembly.GetType(fullName, false);
                            if (result != null)
                            {
                                break;
                            }
                        }
                        catch
                        {
                            // Ignorado: assembly sem o tipo.
                        }
                    }
                }
                catch
                {
                    // Ignorado: lista de assemblies indisponivel.
                }
            }

            TypeCache[key] = result;
            return result;
        }
    }
}
