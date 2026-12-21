using Microsoft.AspNetCore.Components;
using QuizTrainer.Services;

namespace QuizTrainer.Components;

/// <summary>A page or component that shows interface texts: it draws itself again when the language changes.</summary>
public abstract class LocalizedComponent : ComponentBase, IDisposable
{
    [Inject] protected Texts T { get; set; } = default!;

    private bool _listening;

    public override Task SetParametersAsync(ParameterView parameters)
    {
        if (!_listening)
        {
            T.Changed += OnLanguageChanged;
            _listening = true;
        }
        return base.SetParametersAsync(parameters);
    }

    private void OnLanguageChanged() => InvokeAsync(StateHasChanged);

    public virtual void Dispose()
    {
        if (_listening) T.Changed -= OnLanguageChanged;
        _listening = false;
    }
}
