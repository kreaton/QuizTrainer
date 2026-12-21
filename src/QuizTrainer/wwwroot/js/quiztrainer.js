// Remembers the interface language. Blazor calls these through JS interop.
window.quizTrainer = {
    // The language to start in: ?lang= in the address, then the saved choice, then the browser's languages.
    startLanguage: function (supported) {
        var match = function (code) {
            if (!code) return null;
            code = String(code).toLowerCase();
            if (supported.indexOf(code) >= 0) return code;
            var base = code.split(/[-_]/)[0];
            return supported.indexOf(base) >= 0 ? base : null;
        };
        var saved = null;
        try { saved = localStorage.getItem('quizTrainer.language'); } catch (e) { }
        var wanted = [new URLSearchParams(location.search).get('lang'), saved]
            .concat(navigator.languages || [navigator.language]);
        for (var i = 0; i < wanted.length; i++) {
            var found = match(wanted[i]);
            if (found) { document.documentElement.lang = found; return found; }
        }
        return supported[0];
    },
    saveLanguage: function (code) {
        document.documentElement.lang = code;
        try { localStorage.setItem('quizTrainer.language', code); } catch (e) { }
    }
};
