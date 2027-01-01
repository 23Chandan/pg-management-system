const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const { handleApiUnauthorized, requireAuth, requireRole } = require('../middleware/authMiddleware');
const { setFlash } = require('../middleware/flash');
const { attachPropertySetupRoutes } = require('../services/propertySetupRoutes');
const { attachGuestDetailRoute } = require('../services/guestDetailRoute');
const { resolveFrontendBaseUrl } = require('../services/appUrl');

const router = express.Router();

function normalizeIdArray(val) {
    if (!val) return [];
    const arr = Array.isArray(val) ? val : [val];
    return arr.map(Number).filter(n => Number.isInteger(n) && n > 0);
}

router.use(requireAuth, requireRole('PgOwner'));

router.get('/', async (req, res) => {
    let propertyId = null;
    if (req.query.propertyId !== undefined) {
        const rawProp = String(req.query.propertyId).trim();
        if (!rawProp || rawProp.toLowerCase() === 'all') {
            res.clearCookie('pgms_selected_property_id', { path: '/' });
            propertyId = null;
        } else {
            const parsed = Number(rawProp);
            if (Number.isInteger(parsed) && parsed > 0) {
                res.cookie('pgms_selected_property_id', String(parsed), { path: '/', maxAge: 30 * 24 * 60 * 60 * 1000, sameSite: 'lax' });
                propertyId = parsed;
            }
        }
    } else {
        const cookieProp = Number(req.cookies?.pgms_selected_property_id);
        if (Number.isInteger(cookieProp) && cookieProp > 0) {
            propertyId = cookieProp;
        }
    }
    const bedStatus = req.query.status || '';
    const activeTab = req.query.tab || 'bedmap';
    if (['team', 'staff', 'operations'].includes(activeTab)) {
        setFlash(res, 'info', 'This module is coming soon.');
        return res.redirect('/owner');
    }
    const staffRole = req.query.staffRole || '';
    const staffStatus = req.query.staffStatus || '';
    const staffSearch = req.query.staffSearch || '';
    const payStatus = req.query.payStatus || '';
    const payMode = req.query.payMode || '';
    const payType = req.query.payType || '';
    const ledgerMonth = req.query.ledgerMonth || '';
    const api = createApiClient(req.authToken);

    try {
        const [
            propertiesRes,
            occupancyRes,
            managersRes,
            guestsRes,
            bookingsRes,
            invoicesRes,
            communicationsRes,
            staffRes,
            onboardingPaymentsRes,
            expensesRes,
            profitLedgerRes,
            salaryPaymentsRes,
            electricityRes,
            complaintsRes,
            foodMenusRes,
            noticesRes,
            pendingApprovalsRes,
            pendingVerificationsRes,
            onboardingInvitesRes,
            billingRulesRes,
            acMeterRoomsRes,
            acMeterReadingsRes
        ] = await Promise.all([
            api.get('/api/properties'),
            api.get('/api/rooms/occupancy', {
                params: {
                    ...(propertyId ? { propertyId } : {}),
                    ...(bedStatus ? { status: bedStatus } : {})
                }
            }),
            api.get('/api/users', { params: { role: 'PgManager' } }),
            api.get('/api/guests', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/bookings', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/invoices', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/communications', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/staff', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/onboarding-payments', {
                params: {
                    ...(propertyId ? { propertyId } : {}),
                    ...(payStatus ? { status: payStatus } : {}),
                    ...(payMode ? { mode: payMode } : {}),
                    ...(payType ? { type: payType } : {})
                }
            }),
            api.get('/api/expenses', {
                params: {
                    ...(propertyId ? { propertyId } : {}),
                    ...(ledgerMonth ? { month: ledgerMonth } : {})
                }
            }),
            api.get('/api/expenses/profit-ledger', {
                params: {
                    ...(propertyId ? { propertyId } : {}),
                    ...(ledgerMonth ? { month: ledgerMonth } : {})
                }
            }),
            api.get('/api/staff/salary-payments', {
                params: {
                    ...(propertyId ? { propertyId } : {}),
                    ...(ledgerMonth ? { month: ledgerMonth } : {})
                }
            }),
            api.get('/api/electricity', {
                params: {
                    ...(propertyId ? { propertyId } : {}),
                    ...(ledgerMonth ? { billingMonth: ledgerMonth } : {})
                }
            }),
            api.get('/api/complaints', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/food-menus', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/notices', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/invoices/pending-approvals', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/guests/pending-verifications', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/onboarding-invites', {
                params: {
                    ...(propertyId ? { propertyId } : {}),
                    frontendBaseUrl: resolveFrontendBaseUrl(req)
                }
            }).catch(() => ({ data: [] })),
            api.get('/api/billing-rules', {
                params: propertyId ? { propertyId } : {}
            }).catch(() => ({ data: [] })),
            api.get('/api/ac-meters/rooms', {
                params: propertyId ? { propertyId } : {}
            }).catch(() => ({ data: [] })),
            api.get('/api/ac-meters/readings', {
                params: propertyId ? { propertyId } : {}
            }).catch(() => ({ data: [] }))
        ]);

        const propertiesList = Array.isArray(propertiesRes.data) ? propertiesRes.data : [];
        const settingsEntries = await Promise.all(
            propertiesList.map(async (p) => {
                try {
                    const r = await api.get(`/api/properties/${p.id}/payment-settings`);
                    return [p.id, r.data];
                } catch {
                    return [p.id, null];
                }
            })
        );
        const paymentSettingsMap = Object.fromEntries(settingsEntries.filter(([, v]) => Boolean(v)));
        const activeSettingsPropId = propertyId || (propertiesList[0] && propertiesList[0].id) || null;
        const paymentSettings = activeSettingsPropId ? (paymentSettingsMap[activeSettingsPropId] || null) : null;

        return res.render('owner/dashboard', {
            title: 'Owner Dashboard',
            activeTab,
            properties: propertiesList,
            selectedPropertyId: activeSettingsPropId,
            paymentSettings,
            paymentSettingsMap,
            occupancy: occupancyRes.data,
            managers: managersRes.data,
            guests: guestsRes.data,
            bookings: bookingsRes.data,
            invoices: invoicesRes.data,
            communications: communicationsRes.data,
            staff: staffRes.data,
            onboardingPayments: onboardingPaymentsRes.data,
            expenses: expensesRes.data,
            profitLedger: profitLedgerRes.data,
            salaryPayments: salaryPaymentsRes.data,
            electricityReadings: electricityRes.data,
            complaints: complaintsRes.data,
            foodMenus: foodMenusRes.data,
            notices: noticesRes.data,
            pendingApprovals: pendingApprovalsRes.data,
            pendingVerifications: pendingVerificationsRes.data,
            onboardingInvites: onboardingInvitesRes.data,
            billingRules: billingRulesRes.data || [],
            acMeterRooms: acMeterRoomsRes?.data || [],
            acMeterReadings: acMeterReadingsRes?.data || [],
            filters: { propertyId, status: bedStatus, staffRole, staffStatus, staffSearch, payStatus, payMode, payType, ledgerMonth },
            returnTo: `/owner?tab=${encodeURIComponent(activeTab)}${propertyId ? `&propertyId=${propertyId}` : ''}${bedStatus ? `&status=${encodeURIComponent(bedStatus)}` : ''}${ledgerMonth ? `&ledgerMonth=${encodeURIComponent(ledgerMonth)}` : ''}${payStatus ? `&payStatus=${encodeURIComponent(payStatus)}` : ''}${payMode ? `&payMode=${encodeURIComponent(payMode)}` : ''}${payType ? `&payType=${encodeURIComponent(payType)}` : ''}`
        });
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to load Owner dashboard.'));
        return res.render('owner/dashboard', {
            title: 'Owner Dashboard',
            activeTab,
            properties: [],
            selectedPropertyId: null,
            paymentSettings: null,
            paymentSettingsMap: {},
            occupancy: {
                summary: { totalRooms: 0, totalBeds: 0, availableBeds: 0, reservedBeds: 0, occupiedBeds: 0, maintenanceBeds: 0, occupancyRatePercent: 0 },
                rooms: []
            },
            managers: [],
            guests: [],
            bookings: [],
            invoices: [],
            communications: [],
            staff: [],
            onboardingPayments: [],
            expenses: [],
            profitLedger: null,
            salaryPayments: [],
            electricityReadings: [],
            complaints: [],
            foodMenus: [],
            notices: [],
            pendingApprovals: [],
            pendingVerifications: [],
            onboardingInvites: [],
            billingRules: [],
            acMeterRooms: [],
            acMeterReadings: [],
            filters: { propertyId, status: bedStatus, staffRole, staffStatus, staffSearch, payStatus, payMode, payType, ledgerMonth },
            returnTo: '/owner'
        });
    }
});

router.get('/staff', (req, res) => {
    return res.redirect('/owner?tab=staff');
});

attachPropertySetupRoutes(router, { basePath: '/owner', isAdmin: false });
attachGuestDetailRoute(router, { basePath: '/owner', backTab: 'bookings' });

router.post('/managers', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        await api.post('/api/users', {
            fullName: req.body.fullName,
            email: req.body.email,
            phone: req.body.phone,
            password: req.body.password,
            role: 'PgManager',
            propertyIds: normalizeIdArray(req.body.propertyIds)
        });
        setFlash(res, 'success', `Manager "${req.body.fullName}" created and assigned.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to create manager.'));
    }
    return res.redirect('/owner?tab=team');
});

router.post('/managers/:id/properties', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        await api.put(`/api/users/${req.params.id}/properties`, {
            propertyIds: normalizeIdArray(req.body.propertyIds)
        });
        setFlash(res, 'success', 'Manager property access updated.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to update manager assignments.'));
    }
    return res.redirect('/owner?tab=team');
});

router.post('/users/:id/status', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        await api.patch(`/api/users/${req.params.id}/status`, {
            isActive: req.body.isActive === 'true'
        });
        setFlash(res, 'success', 'Account status updated.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to update account status.'));
    }
    return res.redirect('/owner?tab=team');
});

function buildStaffPayload(body) {
    const email = body.email && String(body.email).trim() ? String(body.email).trim() : null;
    const shiftTimings = body.shiftTimings && String(body.shiftTimings).trim() ? String(body.shiftTimings).trim() : null;
    const idProofType = body.idProofType && String(body.idProofType).trim() ? String(body.idProofType).trim() : null;
    const idProofNumber = body.idProofNumber && String(body.idProofNumber).trim() ? String(body.idProofNumber).trim() : null;

    return {
        propertyId: Number(body.propertyId),
        fullName: String(body.fullName || '').trim(),
        phone: String(body.phone || '').trim(),
        email,
        role: body.role,
        shiftTimings,
        monthlySalary: Number(body.monthlySalary || 0),
        joiningDate: body.joiningDate,
        idProofType,
        idProofNumber,
        isActive: body.isActive === 'on' || body.isActive === 'true'
    };
}

router.post('/staff', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        const payload = buildStaffPayload(req.body);
        await api.post('/api/staff', payload);
        setFlash(res, 'success', `Staff member "${payload.fullName}" added.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to add staff member.'));
    }
    return res.redirect('/owner?tab=staff');
});

router.post('/staff/:id', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        const payload = buildStaffPayload(req.body);
        await api.put(`/api/staff/${req.params.id}`, payload);
        setFlash(res, 'success', `Staff member "${payload.fullName}" updated.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to update staff member.'));
    }
    return res.redirect('/owner?tab=staff');
});

router.post('/staff/:id/status', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        const isActive = req.body.isActive === 'true';
        await api.patch(`/api/staff/${req.params.id}/status`, { isActive });
        setFlash(res, 'success', `Staff member marked as ${isActive ? 'Active' : 'Inactive'}.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to update staff status.'));
    }
    return res.redirect('/owner?tab=staff');
});

router.post('/staff/:id/delete', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        await api.delete(`/api/staff/${req.params.id}`);
        setFlash(res, 'info', 'Staff member removed.');
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to remove staff member.'));
    }
    return res.redirect('/owner?tab=staff');
});

router.post('/staff/:id/pay-salary', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        await api.post(`/api/staff/${req.params.id}/pay-salary`, {
            month: req.body.month,
            amountPaid: Number(req.body.amountPaid),
            paidDate: req.body.paidDate,
            paymentMode: req.body.paymentMode,
            notes: req.body.notes || null
        });
        setFlash(res, 'success', `Salary payment recorded for ${req.body.month}.`);
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to record staff salary payment.'));
    }
    return res.redirect('/owner?tab=staff');
});

module.exports = router;
