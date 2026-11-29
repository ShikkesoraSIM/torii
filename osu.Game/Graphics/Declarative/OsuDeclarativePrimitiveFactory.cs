// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Declarative;
using osu.Framework.Graphics.Declarative.Primitives;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Graphics.Backdrops;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Graphics.Declarative
{
    /// <summary>
    /// <c>osu.Game</c>-themed primitive factory plugging <see cref="OsuScrollContainer"/>, <see cref="OsuSpriteText"/>,
    /// <see cref="OsuTextBox"/>, <see cref="OsuFont"/>, and <see cref="GlassBackdrop"/> into
    /// <c>osu.Framework</c>'s declarative UI renderer.
    /// </summary>
    public sealed class OsuDeclarativePrimitiveFactory : DefaultDeclarativePrimitiveFactory
    {
        public static new OsuDeclarativePrimitiveFactory Instance { get; } = new();

        public override Drawable CreateScroll() => new OsuDeclarativeScroll();

        public override DeclarativeBox CreateBox() => new DeclarativeBox
        {
            BackdropFactory = createGlassBackdrop,
        };

        public override SpriteText CreateText() => new OsuDeclarativeText();

        public override Drawable CreateInput() => new OsuDeclarativeInput();

        public static FontUsage ResolveOsuFont(float size, string? weight)
        {
            FontWeight mapped = (weight ?? string.Empty).Trim().ToLowerInvariant() switch
            {
                "bold" or "700" or "800" => FontWeight.Bold,
                "semibold" or "600"      => FontWeight.SemiBold,
                "light" or "300"         => FontWeight.Light,
                _                        => FontWeight.Regular,
            };

            return OsuFont.GetFont(size: size, weight: mapped);
        }

        private static Drawable createGlassBackdrop(float blurSigma, float frameBufferScale) => new GlassBackdrop
        {
            RelativeSizeAxes = Axes.Both,
            BlurSigma = blurSigma,
            FrameBufferScale = frameBufferScale,
            TintColour = Color4.Transparent,
        };
    }

    public partial class OsuDeclarativeScroll : OsuScrollContainer, IDeclarativeNodeHost
    {
        public DeclarativeNode? Node { get; set; }

        public OsuDeclarativeScroll()
            : base(Direction.Vertical)
        {
        }
    }

    public partial class OsuDeclarativeText : OsuSpriteText, IDeclarativeDrawable
    {
        public DeclarativeNode? Node { get; set; }
        public Action? OnClickAction { get; set; }
        public Action<bool>? OnHoverChanged { get; set; }
        public Action<Vector2>? OnDragDelta { get; set; }
        public Action? OnDragEnded { get; set; }
        public DeclarativeInteractionState InteractionState { get; } = new();

        public override bool DragBlocksClick => false;

        protected override bool OnHover(HoverEvent e) => DeclarativeInteraction.OnHover(this);
        protected override void OnHoverLost(HoverLostEvent e) => DeclarativeInteraction.OnHoverLost(this);
        protected override bool OnMouseDown(MouseDownEvent e) => DeclarativeInteraction.OnMouseDown(this, e);
        protected override void OnMouseUp(MouseUpEvent e) => DeclarativeInteraction.OnMouseUp(this);
        protected override bool OnClick(ClickEvent e) => DeclarativeInteraction.OnClick(this);
        protected override bool OnDragStart(DragStartEvent e) => DeclarativeInteraction.OnDragStart(this);
        protected override void OnDrag(DragEvent e) => DeclarativeInteraction.OnDrag(this, e);
        protected override void OnDragEnd(DragEndEvent e) => DeclarativeInteraction.OnDragEnd(this);

        public OsuDeclarativeText()
        {
            Font = OsuFont.GetFont(size: 16);
        }
    }

    public partial class OsuDeclarativeInput : OsuTextBox, IDeclarativeNodeHost
    {
        public DeclarativeNode? Node { get; set; }
    }
}
