const crypto = require('crypto');
const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const { requireAuth, requireRole } = require('../middleware/authMiddleware');
const { setFlash } = require('../middleware/flash');

const router = express.Router();

router.use(requireAuth, requireRole('Guest'));

router.get('/', async (req, res) => {
    const api = createApiClient(req.authToken);

    try {
        const [staysRes, invoicesRes] = await Promise.all([
            api.get('/api/guests/my-stay'),
            api.get('/api/invoices')
        ]);

        const stays = staysRes.data || [];
        const invoices = invoicesRes.data || [];
        const activeStay = stays.find(s => s.isActive) || stays[0] || null;
        const totalDue = invoices.reduce((sum, inv) => sum + Number(inv.balanceDue || 0), 0);
        const totalPaid = invoices.reduce((sum, inv) => sum + Number(inv.amountPaid || 0), 0);
        const payments = invoices
            .flatMap(inv => (inv.payments || []).map(p => ({ ...p, billingMonth: inv.billingMonth })))
            .sort((a, b) => new Date(b.paidAt) - new Date(a.paidAt));

        return res.render('guest/dashboard', {
            title: 'Guest Portal — Pay Rent Online',
            stays,
            activeStay,
            invoices,
            payments,
            totals: {
                totalDue,
                totalPaid,
                unpaidCount: invoices.filter(i => i.status !== 'Paid').length
            }
        });
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to load Guest Portal.'));
        return res.render('guest/dashboard', {
            title: 'Guest Portal — Pay Rent Online',
            stays: [],
            activeStay: null,
            invoices: [],
            payments: [],
            totals: { totalDue: 0, totalPaid: 0, unpaidCount: 0 }
        });
    }
});

router.post('/invoices/:id/razorpay-order', async (req, res) => {
    const api = createApiClient(req.authToken);

    try {
        const { data } = await api.post(`/api/invoices/${req.params.id}/razorpay-order`);
        return res.json(data);
    } catch (err) {
        return res.status(err.response?.status || 400).json({
            message: extractApiError(err, 'Unable to initiate Razorpay order.')
        });
    }
});

router.post('/invoices/:id/simulate-payment', async (req, res) => {
    const secret = process.env.RAZORPAY_WEBHOOK_SECRET || 'pgms_dev_razorpay_webhook_secret_2026';
    const orderId = req.body.orderId;
    const amountInPaise = Number(req.body.amountInPaise);
    const method = req.body.method || 'upi';

    if (!orderId || !Number.isFinite(amountInPaise) || amountInPaise <= 0) {
        setFlash(res, 'danger', 'Invalid simulated payment parameters.');
        return res.redirect('/guest');
    }

    const payload = JSON.stringify({
        event: 'payment.captured',
        payload: {
            payment: {
                entity: {
                    id: `pay_sim_${crypto.randomBytes(8).toString('hex')}`,
                    order_id: orderId,
                    amount: Math.round(amountInPaise),
                    method,
                    notes: {
                        invoiceId: String(req.params.id)
                    }
                }
            }
        }
    });

    const signature = crypto
        .createHmac('sha256', secret)
        .update(payload)
        .digest('hex');

    try {
        const api = createApiClient();
        await api.post('/api/webhooks/razorpay', payload, {
            headers: {
                'Content-Type': 'application/json',
                'X-Razorpay-Signature': signature
            },
            transformRequest: [(data) => data]
        });
        setFlash(res, 'success', 'Online payment captured and receipt generated!');
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Simulated Razorpay capture failed.'));
    }

    return res.redirect('/guest');
});

module.exports = router;
