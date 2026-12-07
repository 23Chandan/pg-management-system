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

const { flashMiddleware } = require('./middleware/flash');
const {
    attachUserIfPresent,
    noCacheProtectedRoutes,
    handleApiUnauthorized
} = require('./middleware/authMiddleware');
const { buildWhatsAppLink, normalizeWhatsAppPhone } = require('./services/whatsappHelper');
const { createCsrfProtection } = require('./middleware/csrfProtection');

const authRoutes = require('./routes/authRoutes');
const publicRoutes = require('./routes/publicRoutes');
const adminRoutes = require('./routes/adminRoutes');
const ownerRoutes = require('./routes/ownerRoutes');
const managerRoutes = require('./routes/managerRoutes');
const guestRoutes = require('./routes/guestRoutes');
const opsRoutes = require('./routes/opsRoutes');

const app = express();
app.set('trust proxy', 1);
const PORT = Number(process.env.PORT || 3000);

app.set('view engine', 'ejs');
app.set('views', path.join(__dirname, 'views'));
app.locals.buildWhatsAppLink = buildWhatsAppLink;
app.locals.normalizeWhatsAppPhone = normalizeWhatsAppPhone;

app.use(express.json({ limit: '5mb' }));
app.use(express.urlencoded({ extended: true, limit: '5mb' }));
app.use(cookieParser());

const allowedBrowserOrigins = (process.env.FRONTEND_ORIGIN ||
    (activeEnv === 'development' ? 'http://localhost:3000' : ''))
    .split(',')
    .map((value) => value.trim())
    .filter(Boolean);
if (allowedBrowserOrigins.length === 0) {
    throw new Error('FRONTEND_ORIGIN must contain at least one trusted origin outside Development.');
}
app.use(createCsrfProtection(allowedBrowserOrigins));

app.use(express.static(path.join(__dirname, 'public')));

app.use(flashMiddleware);
app.use(attachUserIfPresent);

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
    console.error('Unhandled BFF error:', err);
    res.status(500).render('error', {
        title: 'Server Error',
        statusCode: 500,
        message: err.message || 'An unexpected server error occurred.'
    });
});

app.listen(PORT, () => {
    console.log(`PG Management Frontend BFF [${activeEnv}] listening on http://localhost:${PORT}`);
});
