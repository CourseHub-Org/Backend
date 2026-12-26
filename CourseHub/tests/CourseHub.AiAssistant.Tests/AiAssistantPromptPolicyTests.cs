using CourseHub.Services;
using Xunit;

namespace CourseHub.AiAssistant.Tests;

public sealed class AiAssistantPromptPolicyTests
{
    [Theory]
    [InlineData("make a website for an e-commerce store")]
    [InlineData("make a website using HTML and CSS and merge the code")]
    [InlineData("اعمل موقع كامل للتجارة الإلكترونية")]
    public void FullProjectRequest_IsRefused(string prompt)
    {
        Assert.Equal(AiAssistantPromptPolicy.ScopeRefusal,
            AiAssistantPromptPolicy.GetRefusal(prompt, AiActionType.Custom));
    }

    [Fact]
    public void GeneralQuestion_IsRefused()
    {
        Assert.Equal(AiAssistantPromptPolicy.ScopeRefusal,
            AiAssistantPromptPolicy.GetRefusal("What is the weather today?", AiActionType.Custom));
    }

    [Fact]
    public void FileSummaryRequest_IsAllowedToReachScopeClassifier()
    {
        Assert.Null(AiAssistantPromptPolicy.GetRefusal("لخّص الملف", AiActionType.Custom));
    }

    [Fact]
    public void ProgrammingQuestionAction_IsAllowedForFileBoundClassification()
    {
        Assert.Null(AiAssistantPromptPolicy.GetRefusal("حل السؤال الموجود في الملف", AiActionType.SolveQuestions));
    }

    [Fact]
    public void FullProjectInstructionInExtractedFile_IsRecognized()
    {
        Assert.True(AiAssistantPromptPolicy.IsFullProjectRequest("Task: make a website for an e-commerce store"));
    }

    [Fact]
    public void ExplicitSingleSmallPageQuestion_IsNotClassifiedAsAFullProject()
    {
        Assert.False(AiAssistantPromptPolicy.IsFullProjectRequest("Create a single small page using HTML and CSS."));
    }

    [Fact]
    public void MultipleCodeAndDiagramBlocks_AreAllowedWhenTheyAnswerFileQuestions()
    {
        var completeExamAnswer = "Form solution ```html\n<form></form>\n``` Sitemap ```text\nHome\n└── Orders\n```";
        Assert.False(AiAssistantPromptPolicy.ContainsFullProjectOutput(completeExamAnswer));
    }
}
