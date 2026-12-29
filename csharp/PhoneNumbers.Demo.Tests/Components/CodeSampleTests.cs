using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using PhoneNumbers.Demo.Components;
using Xunit;

namespace PhoneNumbers.Demo.Tests.Components;

public class CodeSampleTests : BunitContext
{
    private const string Code = "var a = \"<b>&\";\nvar b = a;";
    private readonly FakeTimeProvider _time = new();

    public CodeSampleTests()
    {
        Services.AddSingleton<TimeProvider>(_time);
    }

    private IRenderedComponent<CodeSample> RenderSample() => Render<CodeSample>(p => p.Add(s => s.Code, Code));

    [Fact]
    public void shows_the_code_exactly_as_given()
    {
        var cut = RenderSample();

        Assert.Equal(Code, cut.Find("pre").TextContent);
        Assert.Contains("The C# for this", cut.Markup);
    }

    // The block scrolls sideways, so a keyboard user has to be able to reach it and hear its name.
    [Fact]
    public void code_block_is_focusable_and_named()
    {
        var pre = RenderSample().Find("pre");

        Assert.Equal("0", pre.GetAttribute("tabindex"));
        Assert.Equal("The C# for this", pre.GetAttribute("aria-label"));
    }

    [Fact]
    public async Task copy_button_copies_the_code_and_confirms_for_a_moment()
    {
        var copy = JSInterop.SetupVoid("phoneDemo.copyText", _ => true).SetVoidResult();
        var cut = RenderSample();
        Assert.Equal("Copy code", cut.Find("button").TextContent.Trim());

        cut.Find("button").Click();

        Assert.Equal(Code, Assert.Single(copy.Invocations).Arguments[0]);
        cut.WaitForAssertion(() => Assert.Equal("Code copied", cut.Find("button").TextContent.Trim()));

        _time.Advance(TimeSpan.FromMilliseconds(1500));
        await cut.InvokeAsync(() => { }); // let the timer's continuation run
        cut.WaitForAssertion(() => Assert.Equal("Copy code", cut.Find("button").TextContent.Trim()));
    }

    [Fact]
    public async Task copying_again_keeps_the_confirmation_for_its_full_time()
    {
        JSInterop.SetupVoid("phoneDemo.copyText", _ => true).SetVoidResult();
        var cut = RenderSample();

        cut.Find("button").Click();
        _time.Advance(TimeSpan.FromMilliseconds(1000));
        cut.Find("button").Click();

        // The first click's 1.5s timer expires; the second click's does not.
        _time.Advance(TimeSpan.FromMilliseconds(800));
        await cut.InvokeAsync(() => { });
        Assert.Equal("Code copied", cut.Find("button").TextContent.Trim());
    }
}
