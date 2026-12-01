require('dotenv').config();

const path = require('path');
const express = require('express');
const cookieParser = require('cookie-parser');

const { flashMiddleware } = require('./middleware/flash');
const { attachUserIfPresent } = require('./middleware/authMiddleware');

const authRoutes = require('./routes/authRoutes');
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

app.use(express.json());
app.use(express.urlencoded({ extended: true }));
app.use(cookieParser());
app.use(express.static(path.join(__dirname, 'public')));

app.use(flashMiddleware);
app.use(attachUserIfPresent);

app.use('/', authRoutes);
app.use('/admin', adminRoutes);
app.use('/owner', ownerRoutes);
app.use('/manager', managerRoutes);
app.use('/guest', guestRoutes);
app.use('/ops', opsRoutes);

app.use((req, res) => {
    res.status(404).render('error', {
        title: 'Page Not Found',
        statusCode: 404,
        message: 'The page you requested could not be found.'
    });
});

app.use((err, req, res, next) => {
    console.error('Unhandled BFF error:', err);
    res.status(500).render('error', {
        title: 'Server Error',
        statusCode: 500,
        message: err.message || 'An unexpected server error occurred.'
    });
});

app.listen(PORT, () => {
    console.log(`PG Management Frontend BFF listening on http://localhost:${PORT}`);
});
