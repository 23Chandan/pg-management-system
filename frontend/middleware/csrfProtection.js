function createCsrfProtection(allowedOrigins) {
    const origins = new Set((allowedOrigins || []).map((value) => String(value).trim().replace(/\/$/, '')).filter(Boolean));
    return function csrfProtection(req, res, next) {
        const isStateChanging = ['POST', 'PUT', 'PATCH', 'DELETE'].includes(req.method) ||
            (req.method === 'GET' && req.path === '/logout');
        if (!isStateChanging) return next();
        const origin = req.get('origin');
        const referer = req.get('referer');
        let requestOrigin = origin;
        if (!requestOrigin && referer) {
            try { requestOrigin = new URL(referer).origin; } catch { requestOrigin = null; }
        }
        if (!requestOrigin || !origins.has(requestOrigin.replace(/\/$/, ''))) {
            return res.status(403).json({ message: 'Request origin is not allowed.' });
        }
        return next();
    };
}
module.exports = { createCsrfProtection };
