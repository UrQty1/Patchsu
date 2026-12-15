//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu 0002 local test (not part of the patch): profile covers (upload, shared recent covers, file cleanup, profile page, results covers).
// Copy into osu.Game.Tests/Visual/Navigation and run `dotnet test --filter TestSceneProfileCovers`.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Graphics.Sprites;
using osu.Game.LocalProfiles;
using osu.Game.Users;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Navigation
{
    public partial class TestSceneProfileCovers : OsuGameTestScene
    {
        private LocalProfileManager manager => Game.Dependencies.Get<LocalProfileManager>();
        private LocalProfileOverlay overlay => Game.ChildrenOfType<LocalProfileOverlay>().Single();

        private string imageDirectory = null!;

        private FileInfo createImage(int width, int height)
        {
            string path = Path.Combine(imageDirectory, $@"{Guid.NewGuid():N}.png");

            using (var image = new Image<Rgba32>(width, height, new Rgba32(200, 50, 120)))
                image.SaveAsPng(path);

            return new FileInfo(path);
        }

        private bool coverExists(string? file) => file != null && manager.Store.CoverStorage.Exists(file);

        private SpriteIcon? pen() => overlay.ChildrenOfType<SpriteIcon>().FirstOrDefault(i => i.Icon.Equals(FontAwesome.Solid.Pen) && i.IsPresent);

        [Test]
        public void TestCovers()
        {
            LocalProfile first = null!;
            LocalProfile second = null!;
            string firstCover = null!;
            string secondCover = null!;

            AddStep("prepare images", () => Directory.CreateDirectory(imageDirectory = Path.Combine(Path.GetTempPath(), $@"patchsu-covers-{Guid.NewGuid():N}")));
            AddStep("create profiles", () =>
            {
                first = manager.CreateDefaultProfile();
                second = manager.CreateDefaultProfile();
                manager.Switch(first.Id);
            });

            AddStep("upload a big cover", () => manager.UploadCover(first.Id, createImage(3000, 1000)));
            AddAssert("cover set", () => coverExists(firstCover = manager.Store.GetProfile(first.Id)!.CoverFile!));
            AddAssert("cropped to 2000x500", () =>
            {
                using (var stream = manager.Store.CoverStorage.GetStream(firstCover))
                {
                    var info = Image.Identify(stream);
                    return info.Width == 2000 && info.Height == 500;
                }
            });
            AddAssert("small images are not scaled up", () =>
            {
                manager.UploadCover(second.Id, createImage(400, 400));
                secondCover = manager.Store.GetProfile(second.Id)!.CoverFile!;

                using (var stream = manager.Store.CoverStorage.GetStream(secondCover))
                {
                    var info = Image.Identify(stream);
                    return info.Width == 400 && info.Height == 100;
                }
            });
            AddAssert("both recent, newest first", () => manager.Store.GetRecentCovers().SequenceEqual(new[] { secondCover, firstCover }));

            AddStep("first profile uses the second's cover", () => manager.SetCover(first.Id, secondCover));
            AddAssert("shared", () => manager.Store.GetProfile(first.Id)!.CoverFile == secondCover);

            AddStep("second profile uploads three more", () =>
            {
                for (int i = 0; i < 3; i++)
                    manager.UploadCover(second.Id, createImage(2000, 500));
            });
            AddAssert("only four recent", () => manager.Store.GetRecentCovers().Count == LocalProfileStore.MAX_RECENT_COVERS);
            AddAssert("unused fifth cover deleted", () => !coverExists(firstCover));
            AddAssert("cover still used by a profile kept", () => coverExists(secondCover));

            AddStep("first profile uploads one more", () => manager.UploadCover(first.Id, createImage(2000, 500)));
            AddAssert("old shared cover deleted", () => !coverExists(secondCover));

            AddStep("remove first profile's cover", () => manager.SetCover(first.Id, null));
            AddAssert("no cover", () => manager.Store.GetProfile(first.Id)!.CoverFile == null);
            AddAssert("file stays as a recent cover", () => manager.Store.GetRecentCovers().All(coverExists));

            AddStep("unknown files are ignored", () => manager.SetCover(first.Id, @"missing.jpg"));
            AddAssert("still no cover", () => manager.Store.GetProfile(first.Id)!.CoverFile == null);

            AddStep("cover a profile with a recent one", () => manager.SetCover(first.Id, manager.Store.GetRecentCovers()[1]));
            AddUntilStep("page ready", () => Game.ChildrenOfType<LocalProfileOverlay>().SingleOrDefault()?.IsLoaded == true);
            AddStep("open page", () => overlay.Show());
            AddUntilStep("cover drawn on the page", () => overlay.ChildrenOfType<CoverBackground>().SingleOrDefault()?
                                                                 .ChildrenOfType<Sprite>().Any(s => s.Texture != null) == true);

            AddUntilStep("pen shown", () => pen() != null);
            AddWaitStep("let the page slide in", 10);
            AddStep("click pen", () =>
            {
                InputManager.MoveMouseTo(pen()!);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("popover lists every recent cover", () => Game.ChildrenOfType<SpriteIcon>().Count(i => i.Icon.Equals(FontAwesome.Regular.CheckCircle)) == LocalProfileStore.MAX_RECENT_COVERS);
            AddAssert("current one ticked", () => Game.ChildrenOfType<SpriteIcon>().Count(i => i.Icon.Equals(FontAwesome.Regular.CheckCircle) && i.Alpha == 1) == 1);
            AddAssert("remove button shown", () => Game.ChildrenOfType<OsuSpriteText>().Any(t => t.Text.ToString() == @"Remove cover"));

            // Results screens draw covers through the same CoverBackground, by the score's user.
            AddStep("show a cover for the first profile's user", () => Game.Add(new CoverBackground
            {
                Size = new osuTK.Vector2(400, 100),
                Model = manager.Store.GetProfile(first.Id)!.ToUser(),
            }));
            AddUntilStep("local cover drawn", () => Game.ChildrenOfType<CoverBackground>().Count(c => c.ChildrenOfType<Sprite>().Any(s => s.Texture != null)) == 2);

            AddStep("delete first profile", () => manager.Delete(first.Id));
            AddAssert("its recent cover stays", () => manager.Store.GetRecentCovers().All(coverExists));
            AddStep("clean up images", () => Directory.Delete(imageDirectory, true));
        }
    }
}
