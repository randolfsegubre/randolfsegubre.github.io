using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;

namespace Portfolio.Tests;

/// <summary>
/// Guards the responsive rules in the page and stylesheet (ADR-0004, ADR-0008).
/// </summary>
/// <remarks>
/// These cannot replace looking at real screen sizes in a browser (the devlog records those checks),
/// but they stop the rules that make the layout adapt from being quietly removed or contradicted.
/// </remarks>
public sealed partial class ResponsiveDesignTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [GeneratedRegex(@"@media \(max-width: 41\.99rem\) \{(?<body>(?:[^{}]|\{[^{}]*\})*)\}", RegexOptions.Singleline)]
    private static partial Regex PhoneMediaBlock();

    [GeneratedRegex(@"width:\s*\d{3,}px")]
    private static partial Regex FixedPixelWidth();

    private string Css() => File.ReadAllText(Path.Combine(factory.WebRootPath, "css", "site.css"));

    /// <summary>All the phone-width media blocks joined together (the stylesheet has several).</summary>
    private string PhoneRules() => string.Join("\n", PhoneMediaBlock().Matches(Css()).Select(m => m.Groups["body"].Value));

    [Fact]
    public async Task Viewport_meta_scales_to_the_device_and_never_blocks_zoom()
    {
        using var client = factory.CreateClient();
        var page = await new HtmlParser().ParseDocumentAsync(await client.GetStringAsync("/"));

        var content = page.QuerySelector("meta[name='viewport']")?.GetAttribute("content") ?? string.Empty;

        Assert.Contains("width=device-width", content);
        Assert.Contains("initial-scale=1", content);

        // Blocking pinch zoom is an accessibility failure for low-vision visitors.
        Assert.DoesNotContain("user-scalable=no", content);
        Assert.DoesNotContain("maximum-scale", content);
    }

    [Fact]
    public void Layout_uses_relative_units_not_fixed_pixel_widths()
    {
        // A fixed width of hundreds of pixels is what makes pages overflow on phones.
        Assert.Empty(FixedPixelWidth().Matches(Css()).Select(m => m.Value));
    }

    [Fact]
    public void Content_column_grows_on_large_screens_but_is_capped()
    {
        Assert.Contains("--content-width: clamp(60rem, 52vw, 80rem)", Css());
    }

    [Fact]
    public void Phones_show_fewer_smaller_logos_and_larger_screens_larger_ones()
    {
        Assert.Contains(".tech-logo:not(.tech-logo--edge)", PhoneRules());
        Assert.Matches(@"\.tech-logo \{\s*width: 2\.2rem", PhoneRules());
        Assert.Matches(@"@media \(min-width: 120rem\)[^@]*\.tech-logo \{\s*width: 3\.6rem", Css());
    }

    [Fact]
    public void On_ultrawide_screens_the_hero_picture_and_margin_tags_stay_in_a_centered_stage_with_soft_edges()
    {
        var css = Css();

        // Above 121rem (a little over a 1920 pixel screen, so a 1080p monitor with a scrollbar is untouched) the hero's video,
        // floating logos and margin tags are held to a centered stage 120rem wide, so a 3440 pixel monitor does not stretch a
        // 1280 pixel video 2.7 times and crop it to a sliver. Below that the rule does not apply.
        Assert.Matches(@"@media \(min-width: 121rem\)\s*\{\s*\.hero \.code-backdrop,\s*\.hero \.hero-tags \{\s*inset-inline: calc\(\(100% - 120rem\) / 2\);", css);
        Assert.Matches(@"@media \(min-width: 121rem\)[^@]*\.hero \.code-backdrop \{[^}]*mask-image: linear-gradient\(to right, transparent, #000 12rem", css);
        Assert.DoesNotMatch(@"@media \(min-width: 120rem\)[^@]*inset-inline: calc\(\(100% - 120rem\)", css);
    }

    [Fact]
    public void Phones_get_a_swipeable_single_row_navigation_with_touch_sized_links()
    {
        var phone = PhoneRules();

        Assert.Contains("flex-wrap: nowrap", phone);
        Assert.Contains("overflow-x: auto", phone);
        Assert.Contains("min-height: 2.75rem", phone);
    }

    [Fact]
    public void Phones_offset_in_page_anchors_by_the_taller_header()
    {
        var match = Regex.Match(PhoneRules(), @"scroll-padding-top:\s*(?<rem>[\d.]+)rem");

        Assert.True(match.Success, "No scroll-padding-top in the phone rules");
        Assert.True(double.Parse(match.Groups["rem"].Value, System.Globalization.CultureInfo.InvariantCulture) >= 6.5, "Anchors would hide under the two-row phone header");
    }

    [Fact]
    public void Phones_drop_the_costly_card_blur_and_show_fewer_lanes()
    {
        var phone = PhoneRules();

        Assert.Contains("backdrop-filter: none", phone);
        Assert.Contains("--lanes: 3", phone);
    }

    [Fact]
    public void Faint_page_logos_are_clamped_so_the_right_edge_never_cuts_them_off()
    {
        Assert.Contains("left: min(var(--x), calc(100% - 3.4rem))", Css());
    }

    [Fact]
    public void Contact_and_card_links_have_touch_sized_padding()
    {
        Assert.Matches(@"\.contact-link,\s*\.contact-action,\s*\.live-address a,\s*\.card-links a \{[^}]*padding-block: 0\.6rem", Css());
    }

    [Fact]
    public void The_skills_cloud_is_a_square_that_fits_its_box_and_needs_script_so_it_never_scrolls_the_page_sideways()
    {
        var css = Css();

        // Without script the cloud is hidden (the caption list carries the content); script reveals it.
        Assert.Matches(@"\.universe-scroll \{[^}]*display: none", css);
        Assert.Matches(@"\.universe\.is-3d \.universe-scroll \{[^}]*display: block", css);

        // The cloud is square and fits its box, and a vertical swipe still scrolls the page.
        Assert.Matches(@"\.universe-map \{[^}]*aspect-ratio: 1 / 1", css);
        Assert.Matches(@"\.universe\.is-3d \.universe-map \{[^}]*touch-action: pan-y", css);

        // A small sphere gets a larger invisible target so a finger can hit it.
        Assert.Matches(@"\.star::before \{[^}]*inset: -0\.4rem", css);
    }

    [Fact]
    public void Every_animation_stops_for_visitors_who_prefer_reduced_motion()
    {
        var css = Css();

        Assert.Contains("@media (prefers-reduced-motion: reduce)", css);
        Assert.Contains("animation: none !important", css);
    }

    [Fact]
    public void The_reduced_motion_rule_also_covers_pseudo_elements_such_as_the_live_badge_dot()
    {
        // "*" does not match ::before or ::after, so a bare "*" left the pulsing dot on the "Live site" badge running
        // for visitors who asked for no motion. Found in a real browser on 2026-11-14 (getAnimations() listed it).
        var css = Css();
        var start = css.IndexOf("@media (prefers-reduced-motion: reduce)", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var block = css[start..];

        Assert.Matches(@"\*,\s*\*::before,\s*\*::after \{[^}]*animation: none !important", block);
    }
}
