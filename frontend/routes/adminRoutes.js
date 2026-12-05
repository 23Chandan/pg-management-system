const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const {
    ADMIN_OWNER_COOKIE,
    cookieOptions,
    clearCookieOptions,
    handleApiUnauthorized,
    requireAuth,
    requireRole
} = require('../middleware/authMiddleware');
const { setFlash } = require('../middleware/flash');

const router = express.Router();

function normalizeIdArray(val) {
    if (!val) return [];
    const arr = Array.isArray(val) ? val : [val];
    return arr.map(Number).filter(n => Number.isInteger(n) && n > 0);
}

router.use(requireAuth, requireRole('SuperAdmin'));

router.get('/', async (req, res) => {
    const propertyId = req.query.propertyId ? Number(req.query.propertyId) : null;
    const bedStatus = req.query.status || '';
    const activeTab = req.query.tab || 'overview';
    const payStatus = req.query.payStatus || '';
    const payMode = req.query.payMode || '';
    const payType = req.query.payType || '';
    const ledgerMonth = req.query.ledgerMonth || '';

    const unscopedApi = createApiClient(req.authToken, null);
    const scopedApi = createApiClient(req.authToken, req.selectedOwnerId);

    try {
        const ownersPromise = unscopedApi.get('/api/users', { params: { role: 'PgOwner' } });
        const propertiesPromise = scopedApi.get('/api/properties');
        const occupancyPromise = scopedApi.get('/api/rooms/occupancy', {
            params: {
                ...(propertyId ? { propertyId } : {}),
                ...(bedStatus ? { status: bedStatus } : {})
            }
        });
        const managersPromise = scopedApi.get('/api/users', { params: { role: 'PgManager' } });
        const guestsPromise = scopedApi.get('/api/guests', {
            params: propertyId ? { propertyId } : {}
        });
        const bookingsPromise = scopedApi.get('/api/bookings', {
            params: propertyId ? { propertyId } : {}
        });
        const invoicesPromise = scopedApi.get('/api/invoices', {
            params: propertyId ? { propertyId } : {}
        });
        const communicationsPromise = scopedApi.get('/api/communications', {
            params: propertyId ? { propertyId } : {}
        });
        const onboardingPaymentsPromise = scopedApi.get('/api/onboarding-payments', {
            params: {
                ...(propertyId ? { propertyId } : {}),
                ...(payStatus ? { status: payStatus } : {}),
                ...(payMode ? { mode: payMode } : {}),
                ...(payType ? { type: payType } : {})
            }
        });
        const expensesPromise = scopedApi.get('/api/expenses', {
            params: {
                ...(propertyId ? { propertyId } : {}),
                ...(ledgerMonth ? { month: ledgerMonth } : {})
            }
        });
        const profitLedgerPromise = scopedApi.get('/api/expenses/profit-ledger', {
            params: {
                ...(propertyId ? { propertyId } : {}),
                ...(ledgerMonth ? { month: ledgerMonth } : {})
            }
        });
        const electricityPromise = scopedApi.get('/api/electricity', {
            params: {
                ...(propertyId ? { propertyId } : {}),
                ...(ledgerMonth ? { billingMonth: ledgerMonth } : {})
            }
        });
        const complaintsPromise = scopedApi.get('/api/complaints', { params: propertyId ? { propertyId } : {} });
        const foodMenusPromise = scopedApi.get('/api/food-menus', { params: propertyId ? { propertyId } : {} });
        const noticesPromise = scopedApi.get('/api/notices', { params: propertyId ? { propertyId } : {} });
        const pendingApprovalsPromise = scopedApi.get('/api/invoices/pending-approvals', { params: propertyId ? { propertyId } : {} });
        const pendingVerificationsPromise = scopedApi.get('/api/guests/pending-verifications', { params: propertyId ? { propertyId } : {} });
        const onboardingInvitesPromise = scopedApi.get('/api/onboarding-invites', {
            params: {
                ...(propertyId ? { propertyId } : {}),
                frontendBaseUrl: `${req.protocol}://${req.get('host')}`
            }
        }).catch(() => ({ data: [] }));

        const [
            ownersRes,
            propertiesRes,
            occupancyRes,
            managersRes,
            guestsRes,
            bookingsRes,
            invoicesRes,
            communicationsRes,
            onboardingPaymentsRes,
            expensesRes,
            profitLedgerRes,
            electricityRes,
            complaintsRes,
            foodMenusRes,
            noticesRes,
            pendingApprovalsRes,
            pendingVerificationsRes,
            onboardingInvitesRes
        ] = await Promise.all([
            ownersPromise,
            propertiesPromise,
            occupancyPromise,
            managersPromise,
            guestsPromise,
            bookingsPromise,
            invoicesPromise,
            communicationsPromise,
            onboardingPaymentsPromise,
            expensesPromise,
            profitLedgerPromise,
            electricityPromise,
            complaintsPromise,
            foodMenusPromise,
            noticesPromise,
            pendingApprovalsPromise,
            pendingVerificationsPromise,
            onboardingInvitesPromise
        ]);

        const owners = ownersRes.data;
        const selectedOwner = req.selectedOwnerId
            ? owners.find(o => o.id === req.selectedOwnerId) || null
            : null;

        return res.render('admin/dashboard', {
            title: 'SuperAdmin Console',
            activeTab,
            owners,
            selectedOwner,
            properties: propertiesRes.data,
            occupancy: occupancyRes.data,
            managers: managersRes.data,
            guests: guestsRes.data,
            bookings: bookingsRes.data,
            invoices: invoicesRes.data,
            communications: communicationsRes.data,
            onboardingPayments: onboardingPaymentsRes.data,
            expenses: expensesRes.data,
            profitLedger: profitLedgerRes.data,
            electricityReadings: electricityRes.data,
            complaints: complaintsRes.data,
            foodMenus: foodMenusRes.data,
            notices: noticesRes.data,
            pendingApprovals: pendingApprovalsRes.data,
            pendingVerifications: pendingVerificationsRes.data,
            onboardingInvites: onboardingInvitesRes.data,
            filters: { propertyId, status: bedStatus, payStatus, payMode, payType, ledgerMonth },
            returnTo: `/admin?tab=${encodeURIComponent(activeTab)}${propertyId ? `&propertyId=${propertyId}` : ''}${bedStatus ? `&status=${encodeURIComponent(bedStatus)}` : ''}${ledgerMonth ? `&ledgerMonth=${encodeURIComponent(ledgerMonth)}` : ''}${payStatus ? `&payStatus=${encodeURIComponent(payStatus)}` : ''}${payMode ? `&payMode=${encodeURIComponent(payMode)}` : ''}${payType ? `&payType=${encodeURIComponent(payType)}` : ''}`
        });
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to load SuperAdmin console.'));
        return res.render('admin/dashboard', {
            title: 'SuperAdmin Console',
            activeTab,
            owners: [],
            selectedOwner: null,
            properties: [],
            occupancy: {
                summary: { totalRooms: 0, totalBeds: 0, availableBeds: 0, reservedBeds: 0, occupiedBeds: 0, maintenanceBeds: 0, occupancyRatePercent: 0 },
                rooms: []
            },
            managers: [],
            guests: [],
            bookings: [],
            invoices: [],
            communications: [],
            onboardingPayments: [],
            expenses: [],
            profitLedger: null,
            electricityReadings: [],
            complaints: [],
            foodMenus: [],
            notices: [],
            pendingApprovals: [],
            pendingVerifications: [],
            onboardingInvites: [],
            filters: { propertyId, status: bedStatus, payStatus, payMode, payType, ledgerMonth },
            returnTo: '/admin'
        });
    }
});

router.post('/select-owner', (req, res) => {
    const ownerIdRaw = req.body.ownerId;
    if (ownerIdRaw && /^\d+$/.test(String(ownerIdRaw))) {
        res.cookie(ADMIN_OWNER_COOKIE, String(ownerIdRaw), cookieOptions());
        setFlash(res, 'info', `Switched tenant scope to Owner #${ownerIdRaw}.`);
    } else {
        res.clearCookie(ADMIN_OWNER_COOKIE, clearCookieOptions());
        setFlash(res, 'info', 'Switched to Platform-Wide (All Owners) view.');
    }
    return res.redirect('/admin');
});

router.post('/owners', async (req, res) => {
    const api = createApiClient(req.authToken, null);
    try {
        const { data } = await api.post('/api/users', {
            fullName: req.body.fullName,
            email: req.body.email,
            phone: req.body.phone,
            password: req.body.password,
            role: 'PgOwner'
        });
        res.cookie(ADMIN_OWNER_COOKIE, String(data.id), cookieOptions());
        setFlash(res, 'success', `PG Owner "${data.fullName}" created and selected as active owner.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to create PG Owner.'));
    }
    return res.redirect('/admin?tab=owners');
});

router.post('/properties', async (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    try {
        const ownerId = req.body.ownerId ? Number(req.body.ownerId) : req.selectedOwnerId;
        await api.post('/api/properties', {
            ownerId,
            name: req.body.name,
            address: req.body.address,
            city: req.body.city,
            gstin: req.body.gstin || null,
            razorpayKeyId: req.body.razorpayKeyId || null,
            razorpayKeySecret: req.body.razorpayKeySecret || null
        });
        setFlash(res, 'success', `Property "${req.body.name}" created.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to create property.'));
    }
    return res.redirect('/admin?tab=properties');
});

router.post('/managers', async (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    try {
        await api.post('/api/users', {
            fullName: req.body.fullName,
            email: req.body.email,
            phone: req.body.phone,
            password: req.body.password,
            role: 'PgManager',
            ownerId: req.body.ownerId ? Number(req.body.ownerId) : req.selectedOwnerId,
            propertyIds: normalizeIdArray(req.body.propertyIds)
        });
        setFlash(res, 'success', `PG Manager "${req.body.fullName}" created.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to create PG Manager.'));
    }
    return res.redirect('/admin?tab=owners');
});

router.post('/managers/:id/properties', async (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    try {
        await api.put(`/api/users/${req.params.id}/properties`, {
            propertyIds: normalizeIdArray(req.body.propertyIds)
        });
        setFlash(res, 'success', 'Manager property assignments updated.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to update manager assignments.'));
    }
    return res.redirect('/admin?tab=owners');
});

router.post('/users/:id/status', async (req, res) => {
    const api = createApiClient(req.authToken, req.selectedOwnerId);
    try {
        const isActive = req.body.isActive === 'true';
        await api.patch(`/api/users/${req.params.id}/status`, { isActive });
        setFlash(res, 'success', `User status updated.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to update user status.'));
    }
    return res.redirect('/admin?tab=owners');
});

module.exports = router;
