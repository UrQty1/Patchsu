// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.UserInterface;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.UserInterface;
using osu.Game.Screens.Select;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.SongSelect
{
    /// <summary>
    /// Patchsu patch 3: moving the mouse into the left side of song select while a context menu is open does not reset the carousel.
    /// </summary>
    public partial class TestSceneLeftSideContextMenu : OsuManualInputManagerTestScene
    {
        private OsuContextMenuContainer contextMenuContainer = null!;
        private LeftSideInteractionContainer leftSide = null!;
        private MenuBox menuBox = null!;
        private int resetCount;

        [Test]
        public void TestContextMenuPreventsCarouselReset()
        {
            AddStep("create scene", () =>
            {
                resetCount = 0;

                Child = contextMenuContainer = new OsuContextMenuContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Children = new Drawable[]
                        {
                            leftSide = new LeftSideInteractionContainer(() => resetCount++)
                            {
                                RelativeSizeAxes = Axes.Both,
                                Width = 0.5f,
                            },
                            menuBox = new MenuBox
                            {
                                Anchor = Anchor.CentreRight,
                                Origin = Anchor.CentreRight,
                            }
                        }
                    }
                };
            });

            AddStep("move to right side", () => InputManager.MoveMouseTo(menuBox));
            AddStep("open context menu", () => InputManager.Click(MouseButton.Right));
            AddUntilStep("menu is open", () => contextMenuContainer.IsMenuOpen);

            AddStep("move mouse to left side while menu open", () => InputManager.MoveMouseTo(leftSide));
            AddWaitStep("wait frames", 3);
            AddAssert("carousel did not reset", () => resetCount, () => Is.EqualTo(0));

            AddStep("close menu while still on left side", () => contextMenuContainer.CloseMenu());
            AddUntilStep("menu is closed", () => !contextMenuContainer.IsMenuOpen);
            AddWaitStep("wait frames", 3);
            AddAssert("carousel still did not reset", () => resetCount, () => Is.EqualTo(0));

            AddStep("move back to right side", () => InputManager.MoveMouseTo(menuBox));
            AddStep("move to left side with menu closed", () => InputManager.MoveMouseTo(leftSide));
            AddUntilStep("carousel resets normally", () => resetCount == 1);
        }

        private partial class MenuBox : Box, IHasContextMenu
        {
            public MenuBox()
            {
                Size = new Vector2(40);
            }

            public MenuItem[] ContextMenuItems => new MenuItem[]
            {
                new OsuMenuItem("Collections"),
                new OsuMenuItem("Delete"),
            };
        }
    }
}
