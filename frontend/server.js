const fs = require('fs');
const path = require('path');
const dotenv = require('dotenv');

const envArg = process.argv.find((arg) => arg.startsWith('--env='));
const rawEnv = (envArg
    ? envArg.slice('--env='.length)
    : (process.env.APP_ENV || process.env.NODE_ENV || 'development')
).trim().toLowerCase();
const envAliases = { dev: 'development', prod: 'production' };
const activeEnv = envAliases[rawEnv] || rawEnv || 'development';

if (!process.env.NODE_ENV || envArg) {
    process.env.NODE_ENV = activeEnv;
}

for (const fileName of [`.env.${activeEnv}.local`, `.env.${activeEnv}`, '.env']) {
    const envPath = path.join(__dirname, fileName);
    if (fs.existsSync(envPath)) {
        dotenv.config({ path: envPath });
    }
}

const express = require('express');
const cookieParser = require('cookie-parser');
const helmet = require('helmet');

const { flashMiddleware } = require('./middleware/flash');
const {
    attachUserIfPresent,
    noCacheProtectedRoutes,
    handleApiUnauthorized
} = require('./middleware/authMiddleware');
const { csrfOriginCheck } = require('./middleware/csrfProtection');
const { buildWhatsAppLink, normalizeWhatsAppPhone } = require('./services/whatsappHelper');
const { getConfiguredBaseUrl, normalizeOrigin } = require('./services/appUrl');

const authRoutes = require('./routes/authRoutes');
const publicRoutes = require('./routes/publicRoutes');
const adminRoutes = require('./routes/adminRoutes');
const ownerRoutes = require('./routes/ownerRoutes');
const managerRoutes = require('./routes/managerRoutes');
const guestRoutes = require('./routes/guestRoutes');
const opsRoutes = require('./routes/opsRoutes');

const isProduction = activeEnv === 'production' || process.env.NODE_ENV === 'production';
let startupExpectedOrigin = null;
if (isProduction) {
    const rawAppBaseUrl = getConfiguredBaseUrl();
    if (!rawAppBaseUrl) {
        throw new Error('APP_BASE_URL (or RENDER_EXTERNAL_URL on Render) must be configured when running in production.');
    }
    startupExpectedOrigin = normalizeOrigin(rawAppBaseUrl);
    if (!startupExpectedOrigin) {
        throw new Error('APP_BASE_URL must be a valid absolute URL (e.g., https://pg-management-app-0byq.onrender.com).');
    }
    if (process.env.APP_BASE_URL) {
        process.env.APP_BASE_URL = rawAppBaseUrl;
    }
}

const app = express();
app.set('trust proxy', 1);
const PORT = Number(process.env.PORT || 3000);

app.use(helmet({
    crossOriginEmbedderPolicy: false,
    referrerPolicy: { policy: 'strict-origin-when-cross-origin' },
    contentSecurityPolicy: {
        directives: {
            defaultSrc: ["'self'"],
            scriptSrc: [
                "'self'",
                "'unsafe-inline'",
                "'unsafe-eval'",
                'https://cdn.jsdelivr.net',
                'https://cdn.tailwindcss.com',
                'https://unpkg.com',
                'https://maps.googleapis.com',
                'https://sdk.cashfree.com',
                'https://checkout.razorpay.com'
            ],
            scriptSrcAttr: ["'unsafe-inline'"],
            styleSrc: [
                "'self'",
                "'unsafe-inline'",
                'https://cdn.jsdelivr.net',
                'https://unpkg.com',
                'https://fonts.googleapis.com'
            ],
            fontSrc: [
                "'self'",
                'https://cdn.jsdelivr.net',
                'https://fonts.gstatic.com',
                'data:'
            ],
            imgSrc: ["'self'", 'data:', 'blob:', 'https:'],
            connectSrc: [
                "'self'",
                'https://api.razorpay.com',
                'https://lumberjack.razorpay.com',
                'https://api.cashfree.com',
                'https://sandbox.cashfree.com',
                'https://sdk.cashfree.com',
                'https://cdn.jsdelivr.net',
                'https://unpkg.com',
                'https://nominatim.openstreetmap.org',
                'https://maps.googleapis.com',
                'https://maps.gstatic.com'
            ],
            frameSrc: [
                "'self'",
                'https://api.razorpay.com',
                'https://checkout.razorpay.com',
                'https://sdk.cashfree.com',
                'https://payments.cashfree.com',
                'https://payments-test.cashfree.com'
            ],
            formAction: [
                "'self'",
                'https://payments.cashfree.com',
                'https://payments-test.cashfree.com',
                'https://api.razorpay.com'
            ],
            objectSrc: ["'self'", 'data:', 'blob:'],
            upgradeInsecureRequests: isProduction ? [] : null
        }
    }
}));

app.set('view engine', 'ejs');
app.set('views', path.join(__dirname, 'views'));
app.locals.buildWhatsAppLink = buildWhatsAppLink;
app.locals.normalizeWhatsAppPhone = normalizeWhatsAppPhone;
app.locals.normalizeWaPhone = normalizeWhatsAppPhone;

app.get('/health', (req, res) => {
    res.status(200).json({ status: 'ok' });
});

app.use(express.json({ limit: '25mb' }));
app.use(express.urlencoded({ extended: true, limit: '25mb' }));
app.use(cookieParser());
app.get('/api/payments/:id/screenshot', async (req, res) => {
    const axios = require('axios');
    const { API_BASE_URL } = require('./services/apiClient');
    const paymentId = Number(req.params.id);
    if (!Number.isInteger(paymentId) || paymentId <= 0) {
        return res.status(400).end();
    }
    const token = req.cookies?.pgms_token;
    if (!token) {
        return res.status(401).end();
    }
    const headers = { Authorization: `Bearer ${token}` };
    if (req.cookies?.pgms_admin_owner_id) {
        headers['X-Owner-Id'] = String(req.cookies.pgms_admin_owner_id);
    }
    if (req.headers['if-none-match']) {
        headers['If-None-Match'] = req.headers['if-none-match'];
    }
    const sourceType = req.query.sourceType ? `?sourceType=${encodeURIComponent(String(req.query.sourceType))}` : '';
    try {
        const upstream = await axios.get(`${API_BASE_URL}/api/payments/${paymentId}/screenshot${sourceType}`, {
            headers,
            responseType: 'stream',
            timeout: 15000,
            validateStatus: (s) => (s >= 200 && s < 300) || s === 304
        });
        if (upstream.headers['etag']) {
            res.setHeader('ETag', upstream.headers['etag']);
        }
        res.setHeader('Cache-Control', upstream.headers['cache-control'] || 'private, max-age=86400');
        if (upstream.status === 304) {
            upstream.data?.destroy?.();
            return res.status(304).end();
        }
        if (upstream.headers['content-type']) {
            res.setHeader('Content-Type', upstream.headers['content-type']);
        }
        upstream.data.pipe(res);
    } catch (err) {
        res.status(err.response?.status || 404).end();
    }
});
app.get('/api/properties/:propertyId/payment-settings/qr', async (req, res) => {
    const axios = require('axios');
    const { API_BASE_URL } = require('./services/apiClient');
    const propertyId = Number(req.params.propertyId);
    if (!Number.isInteger(propertyId) || propertyId <= 0) {
        return res.status(400).end();
    }
    const headers = {};
    if (req.headers['if-none-match']) {
        headers['If-None-Match'] = req.headers['if-none-match'];
    }
    try {
        const upstream = await axios.get(`${API_BASE_URL}/api/properties/${propertyId}/payment-settings/qr`, {
            headers,
            responseType: 'stream',
            timeout: 15000,
            validateStatus: (s) => (s >= 200 && s < 300) || s === 304
        });
        if (upstream.headers['etag']) {
            res.setHeader('ETag', upstream.headers['etag']);
        }
        res.setHeader('Cache-Control', upstream.headers['cache-control'] || 'public, max-age=86400');
        if (upstream.status === 304) {
            upstream.data?.destroy?.();
            return res.status(304).end();
        }
        if (upstream.headers['content-type']) {
            res.setHeader('Content-Type', upstream.headers['content-type']);
        }
        upstream.data.pipe(res);
    } catch {
        res.status(404).end();
    }
});
app.get('/api/guests/stays/:stayId/aadhaar/:side', async (req, res) => {
    const axios = require('axios');
    const { API_BASE_URL } = require('./services/apiClient');
    const stayId = Number(req.params.stayId);
    const side = String(req.params.side || '').toLowerCase();
    if (!Number.isInteger(stayId) || stayId <= 0 || !['front', 'back'].includes(side)) {
        return res.status(400).end();
    }
    const token = req.cookies?.pgms_token;
    if (!token) {
        return res.status(401).end();
    }
    const headers = { Authorization: `Bearer ${token}` };
    if (req.cookies?.pgms_admin_owner_id) {
        headers['X-Owner-Id'] = String(req.cookies.pgms_admin_owner_id);
    }
    if (req.headers['if-none-match']) {
        headers['If-None-Match'] = req.headers['if-none-match'];
    }
    try {
        const upstream = await axios.get(`${API_BASE_URL}/api/guests/stays/${stayId}/aadhaar/${side}`, {
            headers,
            responseType: 'stream',
            timeout: 15000,
            validateStatus: (s) => (s >= 200 && s < 300) || s === 304
        });
        if (upstream.headers['etag']) {
            res.setHeader('ETag', upstream.headers['etag']);
        }
        res.setHeader('Cache-Control', upstream.headers['cache-control'] || 'private, max-age=86400');
        if (upstream.status === 304) {
            upstream.data?.destroy?.();
            return res.status(304).end();
        }
        if (upstream.headers['content-type']) {
            res.setHeader('Content-Type', upstream.headers['content-type']);
        }
        upstream.data.pipe(res);
    } catch (err) {
        res.status(err.response?.status || 404).end();
    }
});
app.get(['/uploads/upi-qr/:file', '/uploads/payment-screenshots/:file'], async (req, res) => {
    const axios = require('axios');
    const { API_BASE_URL } = require('./services/apiClient');
    const safeFile = path.basename(req.params.file || '');
    const folder = req.path.includes('/upi-qr/') ? 'upi-qr' : 'payment-screenshots';
    if (folder === 'payment-screenshots' && !req.cookies?.pgms_token) {
        return res.status(401).end();
    }
    if (!safeFile || !/^[a-zA-Z0-9._-]+$/.test(safeFile)) {
        return res.status(400).end();
    }
    try {
        const upstream = await axios.get(`${API_BASE_URL}/uploads/${folder}/${safeFile}`, {
            responseType: 'stream',
            timeout: 15000
        });
        if (upstream.headers['content-type']) {
            res.setHeader('Content-Type', upstream.headers['content-type']);
        }
        res.setHeader('Cache-Control', 'public, max-age=3600');
        upstream.data.pipe(res);
    } catch {
        res.status(404).end();
    }
});
app.use('/uploads', (req, res) => res.status(404).end());
app.use(express.static(path.join(__dirname, 'public'), { dotfiles: 'ignore' }));

app.use(flashMiddleware);
app.use(attachUserIfPresent);
app.use(csrfOriginCheck);

app.use('/', authRoutes);
app.use('/', publicRoutes);
app.use('/admin', noCacheProtectedRoutes, adminRoutes);
app.use('/owner', noCacheProtectedRoutes, ownerRoutes);
app.use('/manager', noCacheProtectedRoutes, managerRoutes);
app.use('/guest', noCacheProtectedRoutes, guestRoutes);
app.use('/ops', noCacheProtectedRoutes, opsRoutes);
app.use(['/rooms', '/guests', '/billing'], noCacheProtectedRoutes);

app.use((req, res) => {
    res.status(404).render('error', {
        title: 'Page Not Found',
        statusCode: 404,
        message: 'The page you requested could not be found.'
    });
});

app.use((err, req, res, next) => {
    if (handleApiUnauthorized(err, req, res)) return;
    console.error('Unhandled BFF error:', isProduction ? (err?.message || 'Unexpected error') : err);
    res.status(500).render('error', {
        title: 'Server Error',
        statusCode: 500,
        message: isProduction
            ? 'An unexpected server error occurred. Please try again later.'
            : (err.message || 'An unexpected server error occurred.')
    });
});

process.on('unhandledRejection', (reason) => {
    console.error('[pgms-web] Unhandled promise rejection:', reason);
});

process.on('uncaughtException', (err) => {
    console.error('[pgms-web] Uncaught exception:', err);
});

app.listen(PORT, '0.0.0.0', () => {
    console.log(
        `PG Management Frontend BFF [${activeEnv}] listening on http://localhost:${PORT} ` +
        `(expectedOrigin=${startupExpectedOrigin || 'dynamic'})`
    );
});
