using System.Diagnostics;
using System.Text.Json;

/// <summary>
/// Grades device photos A–D by running ml/predict.py (Python + ONNX Runtime) on the trained model.
/// Paths come from the "ConditionModel" section of appsettings.json, relative to the project folder.
/// If Python or the model is missing, Grade returns null with a reason and the app keeps working (manual grading).
/// </summary>
public class ConditionModel(IConfiguration config, IWebHostEnvironment env, ILogger<ConditionModel> log)
{
    public record Prediction(string Grade, double Confidence, Dictionary<string, double> Probs);
    public record ImageResult(string Path, Prediction? Prediction, string? Error);
    public record Result(List<ImageResult> Images, Prediction? Overall);

    string Resolve(string key, string fallback) => Path.GetFullPath(Path.Combine(env.ContentRootPath, config[$"ConditionModel:{key}"] ?? fallback));
    string Python => Resolve("Python", "ml/.venv/Scripts/python.exe");
    string Script => Resolve("Script", "ml/predict.py");
    string ModelPath => Resolve("Model", "Models/condition_model.onnx");

    /// <summary>Null when the AI can be used, otherwise a short reason it can't.</summary>
    public string? Unavailable =>
        !File.Exists(Python) ? $"Python environment not found ({Python}). See ml/README.md." :
        !File.Exists(Script) ? $"Predictor script not found ({Script})." :
        !File.Exists(ModelPath) ? $"Model file not found ({ModelPath})." : null;

    public async Task<(Result? Result, string? Error)> GradeAsync(IEnumerable<string> imagePaths, CancellationToken ct = default)
    {
        if (Unavailable is string why) return (null, why);
        var psi = new ProcessStartInfo(Python)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(Script)!,
        };
        psi.ArgumentList.Add("-I");          // isolated mode: ignore user site-packages and the working directory
        psi.ArgumentList.Add(Script);
        psi.ArgumentList.Add(ModelPath);
        foreach (var p in imagePaths) psi.ArgumentList.Add(p);
        psi.Environment["PYTHONUTF8"] = "1";
        try
        {
            using var proc = Process.Start(psi)!;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(90));
            var stdout = proc.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = proc.StandardError.ReadToEndAsync(timeout.Token);
            await proc.WaitForExitAsync(timeout.Token);
            if (proc.ExitCode != 0)
            {
                log.LogError("predict.py exited {Code}: {Err}", proc.ExitCode, await stderr);
                return (null, "The AI grader failed to run. Check the app log for details.");
            }
            using var doc = JsonDocument.Parse(await stdout);
            var images = doc.RootElement.GetProperty("images").EnumerateArray().Select(e => new ImageResult(
                e.GetProperty("path").GetString()!,
                e.TryGetProperty("grade", out _) ? ReadPrediction(e) : null,
                e.TryGetProperty("error", out var err) ? err.GetString() : null)).ToList();
            var o = doc.RootElement.GetProperty("overall");
            return (new Result(images, o.ValueKind == JsonValueKind.Null ? null : ReadPrediction(o)), null);
        }
        catch (OperationCanceledException) { return (null, "The AI grader took too long and was stopped."); }
        catch (Exception e)
        {
            log.LogError(e, "Running the AI grader failed");
            return (null, "The AI grader failed to run. Check the app log for details.");
        }
    }

    static Prediction ReadPrediction(JsonElement e) => new(
        e.GetProperty("grade").GetString()!,
        e.GetProperty("confidence").GetDouble(),
        e.GetProperty("probs").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetDouble()));
}
