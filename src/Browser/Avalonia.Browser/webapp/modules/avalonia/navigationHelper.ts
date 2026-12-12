export class NavigationHelper {
    public static addBackHandler(backHandlerCallback: () => Boolean) {
        history.pushState(null, "", window.location.href);
        window.onpopstate = () => {
            const handled = backHandlerCallback();

            if (!handled) {
                history.back();
            } else {
                history.forward();
            }
        };
    }

    public static openUri(uri?: string, target?: string) {
        const opened = window.open(uri, target);
        if (opened) {
            // Cut the link back to the app, so the opened page can't navigate it through window.opener.
            try {
                opened.opener = null;
            } catch {
                // Already cross-origin: nothing to do.
            }
        }
        return !!opened;
    }
}
