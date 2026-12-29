(() => {
    const modal = document.getElementById('dashboard-support-modal');
    if (!modal) return;

    const form = modal.querySelector('form');
    const sendButton = form.querySelector('[type="submit"]');
    const status = form.querySelector('[data-support-status]');
    const defaultError = "We couldn't send your message. Try again or use the email address above.";

    function showStatus(message, className) {
        status.textContent = message;
        status.className = className;
    }

    modal.addEventListener('shown.bs.modal', () => {
        form.querySelector('[name="Subject"]').focus();
    });

    form.addEventListener('submit', async event => {
        event.preventDefault();
        if (sendButton.disabled) return;

        sendButton.disabled = true;
        showStatus('Sending your message…', 'text-muted');

        try {
            const response = await fetch(form.action, {
                method: 'POST',
                body: new FormData(form),
                headers: { Accept: 'application/json' }
            });

            if (response.redirected || response.status === 401) {
                showStatus('Your session has expired. Sign in again to send your message.', 'text-danger');
                return;
            }

            if (response.status === 429) {
                showStatus('Too many messages sent. Wait a few minutes and try again.', 'text-danger');
                return;
            }

            const result = response.headers.get('content-type')?.includes('application/json')
                ? await response.json()
                : null;

            if (response.ok && result?.message) {
                form.reset();
                showStatus(result.message, 'text-success');
            } else {
                showStatus(result?.message ?? defaultError, 'text-danger');
            }
        } catch {
            showStatus(defaultError, 'text-danger');
        } finally {
            sendButton.disabled = false;
        }
    });
})();
