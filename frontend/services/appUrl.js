function resolveFrontendBaseUrl(req) {
    const configured = (process.env.APP_BASE_URL || '').trim().replace(/\/+$/, '');
    if (configured) {
        return configured;
    }

    if (process.env.NODE_ENV === 'production') {
        throw new Error('APP_BASE_URL must be configured in production.');
    }

    return `${req.protocol}://${req.get('host')}`;
}

function getAllowedAppOrigin(req) {
    const configured = (process.env.APP_BASE_URL || '').trim();
    if (configured) {
        try {
            return new URL(configured).origin;
        } catch {
            if (process.env.NODE_ENV === 'production') {
                throw new Error('APP_BASE_URL must be a valid absolute URL.');
            }
        }
    }

    if (process.env.NODE_ENV === 'production') {
        throw new Error('APP_BASE_URL must be configured in production.');
    }

    return `${req.protocol}://${req.get('host')}`;
}

module.exports = {
    resolveFrontendBaseUrl,
    getAllowedAppOrigin
};
