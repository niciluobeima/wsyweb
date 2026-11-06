const { get } = require('../../utils/request');
const fmt = require('../../utils/format');

Page({
  data: {
    loading: true,
    keyword: '',
    list: [],
    total: 0
  },

  onShow() {
    const app = getApp();
    if (app.isLoggedIn()) app.updateAlarmBadge();
    this.load();
    this.startAutoRefresh();
  },

  onHide() {
    this.stopAutoRefresh();
  },

  onUnload() {
    this.stopAutoRefresh();
  },

  /** 每 3 秒静默刷新：在线状态按 15 秒阈值判定，及时看到掉线/恢复 */
  startAutoRefresh() {
    this.stopAutoRefresh();
    this._timer = setInterval(() => {
      if (getApp().isLoggedIn()) this.load(true);
    }, 3000);
  },

  stopAutoRefresh() {
    if (this._timer) {
      clearInterval(this._timer);
      this._timer = null;
    }
  },

  onPullDownRefresh() {
    this.load().then(() => wx.stopPullDownRefresh());
  },

  load(silent) {
    const app = getApp();
    if (!app.isLoggedIn()) {
      this.setData({ loading: false, list: [] });
      return Promise.resolve();
    }

    // 3 秒一刷，网络慢时上一次还没回来就跳过本次，避免请求堆积
    if (this._inFlight) return Promise.resolve();
    this._inFlight = true;

    // silent = 定时刷新，不显示加载态，避免列表闪烁
    if (!silent) this.setData({ loading: true });

    return get('/api/Mini/devices', { keyword: this.data.keyword })
      .then(devices => {
        const list = (devices || []).map(device => ({
          id: device.id,
          deviceNo: device.deviceNo,
          deviceName: device.deviceName,
          areaName: device.areaName,
          deviceTypeName: device.deviceTypeName,
          onlineStatus: device.onlineStatus,
          alarmCount: device.alarmCount,
          lastText: fmt.shortTime(device.lastDataTime),
          items: (device.items || []).map(item => ({
            typeName: item.typeName,
            valueText: item.displayValue,
            unit: item.unit,
            isAlarm: item.isAlarm
          }))
        }));

        this.setData({ list, total: list.length, loading: false });
      })
      .catch(err => {
        this.setData({ loading: false });
        if (silent) return;   // 自动刷新失败不弹提示
        wx.showToast({ title: err.message || '加载失败', icon: 'none' });
      })
      .then(() => {
        this._inFlight = false;
      });
  },

  onKeywordInput(e) {
    this.setData({ keyword: e.detail.value });
  },

  onSearch() {
    this.load();
  },

  onClear() {
    this.setData({ keyword: '' });
    this.load();
  },

  goDetail(e) {
    wx.navigateTo({ url: '/pages/device/detail?id=' + e.currentTarget.dataset.id });
  }
});
