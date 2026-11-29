// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Declarative;
using osu.Framework.Graphics.Declarative.Css;
using osu.Framework.Graphics.Declarative.DevTools;
using osu.Framework.Graphics.Declarative.Primitives;
using osu.Framework.Graphics.Declarative.Skins;
using osuTK;

namespace osu.Game.Tests.NonVisual.Declarative
{
    [TestFixture]
    public class DeclarativeCssEngineTest
    {
        [Test]
        public void TestCustomComponentTagAndPartSelectors()
        {
            const string css = @"
                :root {
                    --accent: #e8524a;
                    --radius: 10px;
                }
                MenuButton {
                    width: 140px;
                    height: 100px;
                    border-radius: var(--radius);
                    transform: skewX(-11deg);
                }
                MenuButton[variant=""play""]::part(bg) {
                    color: var(--accent);
                    backdrop-filter: blur(3.5);
                }
                MenuButton:hover::part(highlight) {
                    opacity: 0.25;
                }
            ";

            var sheet = CssParser.Parse(css, "test.css");
            var engine = new CssEngine();
            engine.SetStylesheets(new[] { sheet });

            var btnDrawable = new DeclarativeContainer();
            var btnNode = new DeclarativeNode("MenuButton", btnDrawable, isCustomComponent: true);
            btnNode.Attributes["variant"] = "play";

            var bgBox = new DeclarativeBox();
            var bgNode = new DeclarativeNode("box", bgBox) { PartName = "bg" };
            btnNode.InsertChild(0, bgNode);

            var hlBox = new DeclarativeBox();
            var hlNode = new DeclarativeNode("box", hlBox) { PartName = "highlight" };
            btnNode.InsertChild(1, hlNode);

            engine.ApplySubtree(btnNode, animate: false);

            Assert.That(btnDrawable.Width, Is.EqualTo(140f).Within(0.01f));
            Assert.That(btnDrawable.Height, Is.EqualTo(100f).Within(0.01f));
            Assert.That(btnDrawable.CornerRadius, Is.EqualTo(10f).Within(0.01f));
            Assert.That(btnDrawable.Masking, Is.True);
            Assert.That(btnDrawable.Shear.X, Is.LessThan(-0.15f));
            Assert.That(bgNode.ComputedDeclarations["color"], Is.EqualTo("#e8524a"));
            Assert.That(bgNode.ComputedDeclarations["backdrop-filter"], Is.EqualTo("blur(3.5)"));
            Assert.That(hlNode.ComputedDeclarations.ContainsKey("opacity"), Is.False);

            // Toggle :hover on MenuButton -> MenuButton:hover::part(highlight) now matches!
            btnNode.SetPseudoState(StylePseudoState.Hover, true);
            engine.ApplySubtree(btnNode, animate: false);

            Assert.That(hlBox.Alpha, Is.EqualTo(0.25f).Within(0.01f));
        }

        [Test]
        public void TestLiveEngineVariablesAndCalc()
        {
            const string css = @"
                CookieLogo {
                    transform: scale(calc(1 + var(--beat-kick) * 0.1));
                }
            ";

            var engine = new CssEngine();
            engine.SetStylesheets(new[] { CssParser.Parse(css, "beat.css") });

            var logoDrawable = new DeclarativeContainer();
            var logoNode = new DeclarativeNode("CookieLogo", logoDrawable, isCustomComponent: true);

            engine.SetLiveEngineVariable("--beat-kick", 0f);
            engine.ApplySubtree(logoNode, animate: false);
            Assert.That(logoNode.UsesLiveEngineVars, Is.True);
            Assert.That(logoDrawable.Scale.X, Is.EqualTo(1.0f).Within(0.001f));

            engine.SetLiveEngineVariable("--beat-kick", 0.8f);
            engine.ApplyLiveVariablesSubtree(logoNode);
            Assert.That(logoDrawable.Scale.X, Is.EqualTo(1.08f).Within(0.001f));
        }

        [Test]
        public void TestSafeRelativeAndAutoSizeAxisSwitching()
        {
            const string css1 = @"MainMenuView::part(bar) { width: 100%; height: 100px; }";
            const string css2 = @"MainMenuView::part(bar) { width: 310px; height: auto; }";
            const string css3 = @"MainMenuView::part(bar) { width: auto; height: 100%; }";

            var engine = new CssEngine();
            var rootNode = new DeclarativeNode("MainMenuView", new DeclarativeContainer(), isCustomComponent: true);
            var barDrawable = new DeclarativeContainer();
            var barNode = new DeclarativeNode("container", barDrawable) { PartName = "bar" };
            rootNode.InsertChild(0, barNode);

            engine.SetStylesheets(new[] { CssParser.Parse(css1) });
            engine.ApplySubtree(rootNode, animate: false);
            Assert.That(barDrawable.RelativeSizeAxes, Is.EqualTo(Axes.X));
            Assert.That(barDrawable.AutoSizeAxes, Is.EqualTo(Axes.None));

            engine.SetStylesheets(new[] { CssParser.Parse(css2) });
            engine.ApplySubtree(rootNode, animate: false);
            Assert.That(barDrawable.RelativeSizeAxes, Is.EqualTo(Axes.None));
            Assert.That(barDrawable.AutoSizeAxes, Is.EqualTo(Axes.Y));
            Assert.That(barDrawable.Width, Is.EqualTo(310f).Within(0.01f));

            engine.SetStylesheets(new[] { CssParser.Parse(css3) });
            engine.ApplySubtree(rootNode, animate: false);
            Assert.That(barDrawable.RelativeSizeAxes, Is.EqualTo(Axes.Y));
            Assert.That(barDrawable.AutoSizeAxes, Is.EqualTo(Axes.X));
        }

        [Test]
        public void TestFlowOrderAndDirectionViaCss()
        {
            const string css = @"
                MainMenuView::part(bar-flow) {
                    -osu-fill-direction: vertical;
                    gap: 12px 8px;
                }
                MainMenuView::part(second) { order: 1; }
                MainMenuView::part(first)  { order: 2; }
            ";

            var engine = new CssEngine();
            engine.SetStylesheets(new[] { CssParser.Parse(css) });

            var rootNode = new DeclarativeNode("MainMenuView", new DeclarativeContainer(), isCustomComponent: true);
            var flowDrawable = new DeclarativeFlow();
            var flowNode = new DeclarativeNode("flow", flowDrawable) { PartName = "bar-flow" };
            rootNode.InsertChild(0, flowNode);

            var firstDrawable = new DeclarativeContainer();
            var secondDrawable = new DeclarativeContainer();
            flowDrawable.Add(firstDrawable);
            flowDrawable.Add(secondDrawable);

            flowNode.InsertChild(0, new DeclarativeNode("container", firstDrawable) { PartName = "first" });
            flowNode.InsertChild(1, new DeclarativeNode("container", secondDrawable) { PartName = "second" });

            engine.ApplySubtree(rootNode, animate: false);

            Assert.That(flowDrawable.Direction, Is.EqualTo(FillDirection.Vertical));
            // CSS `gap: <row-gap> <column-gap>` => Spacing (X = column gap, Y = row gap)
            Assert.That(flowDrawable.Spacing, Is.EqualTo(new Vector2(8f, 12f)));
            Assert.That(flowDrawable.GetLayoutPosition(secondDrawable), Is.LessThan(flowDrawable.GetLayoutPosition(firstDrawable)));
        }

        [Test]
        public void TestSkinDevCommandLineArgs()
        {
            bool prevEnabled = DeclarativeDevMode.IsEnabled;
            string? prevSkin = DeclarativeDevMode.ActiveSkinNameOrPath;

            try
            {
                DeclarativeDevMode.IsEnabled = false;
                DeclarativeDevMode.ActiveSkinNameOrPath = "demo-skin";

                DeclarativeDevMode.ParseCommandLineArgs(new[] { "--skin-dev", "--skin=custom-neon" });

                Assert.That(DeclarativeDevMode.IsEnabled, Is.True);
                Assert.That(DeclarativeDevMode.ActiveSkinNameOrPath, Is.EqualTo("custom-neon"));
            }
            finally
            {
                DeclarativeDevMode.IsEnabled = prevEnabled;
                DeclarativeDevMode.ActiveSkinNameOrPath = prevSkin;
            }
        }

        [Test]
        public void TestSkinRazorDirectiveParser()
        {
            var overrideParsed = SkinRazorDirectiveParser.Parse(
                "/skin/components/MenuButton.razor",
                "components/MenuButton.razor",
                "<host override=\"MenuButton\" variant=\"@Descriptor.Variant\"><box part=\"bg\" /></host>");
            Assert.That(overrideParsed.OverrideTargetTag, Is.EqualTo("MenuButton"));
            Assert.That(overrideParsed.RequiresRazorCompilation, Is.True);

            var hostInsertParsed = SkinRazorDirectiveParser.Parse(
                "/skin/extensions/MenuStatusPill.razor",
                "extensions/MenuStatusPill.razor",
                "<host insert=\"outside-after\" selector=\"MainMenuView::part(bar)\"><box part=\"bg\" /></host>");
            Assert.That(hostInsertParsed.HostInsertDirective, Is.Not.Null);
            Assert.That(hostInsertParsed.HostInsertDirective!.Value.Position, Is.EqualTo(SkinInsertPosition.OutsideAfter));
            Assert.That(hostInsertParsed.HostInsertDirective!.Value.Selector, Is.EqualTo("MainMenuView::part(bar)"));
            Assert.That(hostInsertParsed.RequiresRazorCompilation, Is.True);

            var patchFileParsed = SkinRazorDirectiveParser.Parse(
                "/skin/patches/MainMenuPatches.razor",
                "patches/MainMenuPatches.razor",
                @"
                @* comment *@
                <skin-insert selector='MenuButton[variant=""play""]::part(content)' position=""inside-after"">
                    <span part=""skin-badge"">READY</span>
                </skin-insert>
                <skin-remove selector=""CookieLogo::part(triangles)"" />
                ");
            Assert.That(patchFileParsed.RequiresRazorCompilation, Is.False);
            Assert.That(patchFileParsed.InlinePatches.Count, Is.EqualTo(2));
            Assert.That(patchFileParsed.InlinePatches[0].Action, Is.EqualTo(SkinPatchAction.Insert));
            Assert.That(patchFileParsed.InlinePatches[0].Position, Is.EqualTo(SkinInsertPosition.InsideAfter));
            Assert.That(patchFileParsed.InlinePatches[0].Selector, Is.EqualTo("MenuButton[variant=\"play\"]::part(content)"));
            Assert.That(patchFileParsed.InlinePatches[0].Markup, Is.EqualTo("<span part=\"skin-badge\">READY</span>"));
            Assert.That(patchFileParsed.InlinePatches[1].Action, Is.EqualTo(SkinPatchAction.Remove));
            Assert.That(patchFileParsed.InlinePatches[1].Selector, Is.EqualTo("CookieLogo::part(triangles)"));

            var hostRemoveParsed = SkinRazorDirectiveParser.Parse(
                "/skin/patches/RemoveTriangles.razor",
                "patches/RemoveTriangles.razor",
                "<host remove selector=\"CookieLogo::part(triangles)\" />");
            Assert.That(hostRemoveParsed.RequiresRazorCompilation, Is.False);
            Assert.That(hostRemoveParsed.InlinePatches.Count, Is.EqualTo(1));
            Assert.That(hostRemoveParsed.InlinePatches[0].Action, Is.EqualTo(SkinPatchAction.Remove));
        }
    }
}
