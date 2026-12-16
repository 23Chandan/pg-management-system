const { createApiClient, extractApiError } = require('./apiClient');
const { handleApiUnauthorized } = require('../middleware/authMiddleware');
const { setFlash } = require('../middleware/flash');

function attachGuestDetailRoute(router, { basePath, backTab }) {
    router.get('/guests/:id', async (req, res) => {
        const guestId = Number(req.params.id);
        const listBackUrl = `${basePath}?tab=${encodeURIComponent(backTab)}`;
        if (!Number.isInteger(guestId) || guestId <= 0) {
            setFlash(res, 'danger', 'Invalid guest identifier.');
            return res.redirect(listBackUrl);
        }

        const api = createApiClient(req.authToken, req.selectedOwnerId);

        try {
            const [guestRes, propsRes] = await Promise.all([
                api.get(`/api/guests/${guestId}`),
                api.get('/api/properties').catch(() => ({ data: [] }))
            ]);

            return res.render('shared/guest-details', {
                title: `${guestRes.data.fullName} · Guest Details`,
                basePath,
                backUrl: listBackUrl,
                activeTab: backTab,
                properties: Array.isArray(propsRes.data) ? propsRes.data : [],
                guest: guestRes.data,
                filters: {},
                returnTo: `${basePath}/guests/${guestId}`
            });
        } catch (err) {
            if (handleApiUnauthorized(err, req, res)) return;
            setFlash(res, 'danger', extractApiError(err, 'Unable to load registered guest details.'));
            return res.redirect(listBackUrl);
        }
    });
}

module.exports = { attachGuestDetailRoute };
