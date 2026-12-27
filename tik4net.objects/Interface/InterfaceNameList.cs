using System;
using System.Globalization;
using tik4net.Helpers;

namespace tik4net.Objects.Interface
{
    /// <summary>The value of a command parameter that names several interfaces: <c>ether1,ether2</c>.</summary>
    internal static class InterfaceNameList
    {
        /// <summary>
        /// Joins <paramref name="interfaceNames"/>. Refuses what the router would read as something else: no name at all, an
        /// empty one, and one holding the separator.
        /// </summary>
        internal static string Join(string[] interfaceNames, string argumentName)
        {
            Guard.ArgumentNotNull(interfaceNames, argumentName);
            if (interfaceNames.Length == 0)
                throw new ArgumentException("Name at least one interface.", argumentName);
            foreach (var name in interfaceNames)
            {
                if (string.IsNullOrEmpty(name))
                    throw new ArgumentException("An interface name must not be null or empty.", argumentName);
                if (name.IndexOf(',') >= 0)
                    throw new ArgumentException(string.Format(CultureInfo.InvariantCulture,
                        "'{0}' holds a comma, which separates interfaces in a list. Pass each interface as its own item.", name), argumentName);
            }
            return string.Join(",", interfaceNames);
        }
    }
}
