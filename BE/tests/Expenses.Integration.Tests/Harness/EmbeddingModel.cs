namespace Expenses.Integration.Tests.Harness;

/// <summary>
/// Where the suite finds the real embedding model: <c>BE/.cache/embedding-model</c>, filled by
/// <c>BE/scripts/fetch-embedding-model.sh</c>, which <c>test-be.sh</c> and CI both run first. The real
/// model rather than a fake, because the tokenizer is where a silent fault would hide (D3, D9). A
/// missing directory is not skipped over: the fixture test fails, and says how to fetch it.
/// </summary>
public static class EmbeddingModel
{
    public static string Directory { get; } = Locate();

    private static string Locate()
    {
        var backend = new DirectoryInfo(AppContext.BaseDirectory);

        while (backend is not null && !File.Exists(Path.Combine(backend.FullName, "Expenses.sln")))
        {
            backend = backend.Parent;
        }

        return backend is null
            ? throw new InvalidOperationException("No Expenses.sln above the test output, so no BE/.cache to look in.")
            : Path.Combine(backend.FullName, ".cache", "embedding-model");
    }
}
