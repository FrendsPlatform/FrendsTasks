using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace FrendsTaskAnalyzers.Tests.MigrationAnalyzer;

public class Tests
{
    [Theory, MemberData(nameof(TestCases.Data), MemberType = typeof(TestCases))]
    public async Task ShouldReportExpectedDiagnostics(TestCase testCase)
    {
        var analyzerTest = new CSharpAnalyzerTest<Analyzers.MigrationAnalyzer.MigrationAnalyzer, DefaultVerifier>
        {
            TestCode = testCase.Code,
            TestState = { AdditionalFiles = { (Helpers.TaskMetadataFileName, testCase.MetadataJson) } }
        };
        foreach (var file in testCase.AdditionalFiles)
            analyzerTest.TestState.AdditionalFiles.Add(file);
        foreach (var file in testCase.AnalyzerConfigFiles)
            analyzerTest.TestState.AnalyzerConfigFiles.Add(file);
        analyzerTest.ExpectedDiagnostics.AddRange(testCase.ExpectedDiagnostics);
        await analyzerTest.RunAsync();
    }
}
