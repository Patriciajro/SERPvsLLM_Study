using App.Adapters.Contracts;
using App.Core.Interfaces;

namespace App.Adapters.Services;

public sealed class AdapterStepRunner
{
    public async Task<string> ExecuteAsync(
        IWebTabHost host,
        AdapterStepContract step,
        string promptText,
        CancellationToken cancellationToken = default)
    {
        var action = step.Action.Trim().ToLowerInvariant();

        if (action == "type")
        {
            var script = BuildTypeScript(step.Selector, promptText);
            return await host.ExecuteScriptAsync(script, cancellationToken);
        }

        if (action is "click" or "submit")
        {
            var script = BuildClickScript(step.Selector);
            return await host.ExecuteScriptAsync(script, cancellationToken);
        }

        if (action == "extract")
        {
            var script = $"(() => JSON.stringify({{ links:[...document.querySelectorAll('{Escape(step.Selector)}')].map(a => a.href).filter(Boolean) }}))();";
            return await host.ExecuteScriptAsync(script, cancellationToken);
        }

        // Unsupported actions are no-op by design for now; caller can decide whether to fail.
        return $"unsupported-action:{step.Action}";
    }

    private static string BuildTypeScript(string selector, string value)
    {
        var escapedSelector = Escape(selector);
        var escapedValue = Escape(value);
        return
            "(() => {" +
            $" const selectors = '{escapedSelector}'.split(',').map(s => s.trim()).filter(Boolean);" +
            $" const value = '{escapedValue}';" +
            " for (const sel of selectors) {" +
            "   const el = document.querySelector(sel);" +
            "   if (!el) continue;" +
            "   if ('value' in el) { el.focus(); el.value = value; el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); return 'typed:' + sel; }" +
            "   if (el.isContentEditable) { el.focus(); el.textContent = value; el.dispatchEvent(new Event('beforeinput', { bubbles: true })); el.dispatchEvent(new Event('input', { bubbles: true })); return 'typed:' + sel; }" +
            " }" +
            " return 'selector-not-found-or-not-typeable';" +
            "})();";
    }

    private static string BuildClickScript(string selector)
    {
        var escapedSelector = Escape(selector);
        return
            "(() => {" +
            $" const el = document.querySelector('{escapedSelector}');" +
            " if (!el) return 'selector-not-found';" +
            " el.click();" +
            " return 'clicked';" +
            "})();";
    }

    private static string Escape(string value)
    {
        return value
            .Replace("\\", "\\\\")
            .Replace("'", "\\'")
            .Replace("\r", "\\r")
            .Replace("\n", "\\n");
    }
}
