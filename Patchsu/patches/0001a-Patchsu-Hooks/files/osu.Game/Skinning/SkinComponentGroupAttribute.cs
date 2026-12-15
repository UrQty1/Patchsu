//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;

namespace osu.Game.Skinning
{
    /// <summary>
    /// Patchsu: lists a skinnable component in its own section of the skin editor's component sidebar
    /// (named <see cref="Name"/>) instead of the regular "Components" section.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class SkinComponentGroupAttribute : Attribute
    {
        public string Name { get; }

        public SkinComponentGroupAttribute(string name)
        {
            Name = name;
        }

        /// <summary>
        /// The group of a component type, or null for the regular "Components" section.
        /// </summary>
        public static string? GetGroup(Type type)
            => ((SkinComponentGroupAttribute?)GetCustomAttribute(type, typeof(SkinComponentGroupAttribute)))?.Name;
    }
}
