const { post } = require('../../utils/request');

Page({
  data: {
    realName: '',
    phone: '',
    saving: false,
    tip: ''
  },

  onLoad() {
    const app = getApp();
    const u = app.globalData.userInfo || {};

    this.setData({
      // 自助注册默认叫"微信用户"，别预填进去，让用户自己写
      realName: (u.realName && u.realName !== '微信用户') ? u.realName : '',
      phone: u.phone || ''
    });
  },

  onNameInput(e) {
    this.setData({ realName: e.detail.value, tip: '' });
  },

  onPhoneInput(e) {
    this.setData({ phone: e.detail.value, tip: '' });
  },

  onSave() {
    if (this.data.saving) return;

    const name = (this.data.realName || '').trim();
    const phone = (this.data.phone || '').trim();

    if (!name) {
      this.setData({ tip: '请填写姓名' });
      return;
    }

    if (!/^1\d{10}$/.test(phone)) {
      this.setData({ tip: '请填写 11 位手机号' });
      return;
    }

    this.setData({ saving: true, tip: '' });

    post('/api/Mini/profile', { realName: name, phone: phone })
      .then(() => {
        const app = getApp();
        if (app.globalData.userInfo) {
          app.globalData.userInfo.realName = name;
          app.globalData.userInfo.phone = phone;
        }

        wx.showToast({ title: '已保存', icon: 'success' });
        setTimeout(() => wx.navigateBack(), 700);
      })
      .catch(err => {
        this.setData({ saving: false, tip: (err && err.message) || '保存失败' });
      });
  }
});
