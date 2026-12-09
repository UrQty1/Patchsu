// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;

namespace osu.Game.Screens.Menu
{
    /// <summary>
    /// The Patchsu logo textures, embedded in osu.Game from Textures/Patchsu (see osu.Game/Directory.Build.targets).
    /// </summary>
    public static class PatchsuBrand
    {
        private static IResourceStore<TextureUpload> loader(GameHost host)
            => host.CreateTextureLoaderStore(new NamespacedResourceStore<byte[]>(new DllResourceStore(typeof(PatchsuBrand).Assembly), @"Textures"));

        public static TextureStore CreateStore(IRenderer renderer, GameHost host) => new TextureStore(renderer, loader(host));

        public static LargeTextureStore CreateLargeStore(IRenderer renderer, GameHost host) => new LargeTextureStore(renderer, loader(host));
    }
}
