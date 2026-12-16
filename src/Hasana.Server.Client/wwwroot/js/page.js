export function watchHidden(listener) {
    const hidden = () => {
        if (document.visibilityState === 'hidden')
            listener.invokeMethodAsync('HiddenAsync');
    };
    const left = () => listener.invokeMethodAsync('HiddenAsync');
    document.addEventListener('visibilitychange', hidden);
    window.addEventListener('pagehide', left);
    return {
        remove() {
            document.removeEventListener('visibilitychange', hidden);
            window.removeEventListener('pagehide', left);
        }
    };
}
