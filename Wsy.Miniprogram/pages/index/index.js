const { get } = require('../../utils/request');
const fmt = require('../../utils/format');

Page({
  data: {
    loading: true,
    loggedIn: false,
    overview: null,
    devices: [],
    errorText: '',
    // 1 级 = 现场工作人员：首页以待办（待处理报警）为主，看板放后面
    isStaff: false,
    userName: ''
  },

  onShow() {
    const app = getApp();
    const loggedIn = app.isLoggedIn();
    const profile = (app.globalData && app.globalData.userInfo) || {};

    this.setData({
      loggedIn,
      isStaff: profile.alertLevelSort === 1,
      userName: profile.realName || ''
    });

    if (loggedIn) {
      this.loadAll();
      this.startAutoRefresh();
    } else {
      this.setData({ loading: false });
      app.clearAlarmBadge();
      this.stopAutoRefresh();
    }
  },

  onHide() {
    this.stopAutoRefresh();
  },

  onUnload() {
    this.stopAutoRefresh();
  },

  /** 每 3 秒静默刷新一次：在线状态由后端按 15 秒阈值判定 */
  startAutoRefresh() {
    this.stopAutoRefresh();
    this._timer = setInterval(() => {
      if (getApp().isLoggedIn()) this.loadAll(true);
    }, 3000);
  },

  stopAutoRefresh() {
    if (this._timer) {
      clearInterval(this._timer);
      this._timer = null;
    }
  },

  onPullDownRefresh() {
    this.loadAll().then(() => wx.stopPullDownRefresh());
  },

  loadAll(silent) {
    // 3 秒一刷，网络慢时上一次还没回来就跳过本次，避免请求堆积
    if (this._inFlight) return Promise.resolve();
    this._inFlight = true;

    // silent = 定时刷新，不显示加载态、失败也不弹错误，避免打断用户
    if (!silent) this.setData({ errorText: '' });

    return Promise.all([
      get('/api/Mini/overview'),
      get('/api/Mini/devices')
    ]).then(([overview, devices]) => {
      this.setData({
        overview,
        devices: this.mapDevices(devices || []),
        loading: false
      });

      // 概览里已经带了未处理数，直接用来设角标，省一次请求
      getApp().applyAlarmBadge(overview ? overview.alarmUnhandled : 0);
    }).catch(err => {
      if (silent) return;   // 自动刷新失败保持原样，不打扰
      this.setData({
        loading: false,
        errorText: err.message || '加载失败'
      });
    }).then(() => {
      this._inFlight = false;
    });
  },

  /** 把后端的原始数据加工成模板能直接用的形状 */
  mapDevices(list) {
    return list.map(device => {
      const items = (device.items || []).slice(0, 4).map(item => {
        // 当前值在 min~max 区间里的百分比，用来画阈值进度条
        let pct = 0;
        let hasRange = false;

        const min = item.minValue;
        const max = item.maxValue;
        const val = item.value;

        if (val !== null && val !== undefined && min !== null && max !== null && max > min) {
          hasRange = true;
          pct = Math.round(((val - min) / (max - min)) * 100);
          if (pct < 0) pct = 0;
          if (pct > 100) pct = 100;
        }

        return {
          typeName: item.typeName,
          valueText: item.displayValue,
          unit: item.unit,
          isAlarm: item.isAlarm,
          hasRange,
          pct,
          minText: min === null || min === undefined ? '—' : min,
          maxText: max === null || max === undefined ? '—' : max
        };
      });

      return {
        id: device.id,
        deviceNo: device.deviceNo,
        deviceName: device.deviceName,
        areaName: device.areaName,
        onlineStatus: device.onlineStatus,
        alarmCount: device.alarmCount,
        lastText: fmt.shortTime(device.lastDataTime),
        items
      };
    }).slice(0, 6);
  },

  goDevices() {
    wx.switchTab({ url: '/pages/device/index' });
  },

  goAlarms() {
    wx.switchTab({ url: '/pages/alarm/index' });
  },

  goDetail(e) {
    const id = e.currentTarget.dataset.id;
    wx.navigateTo({ url: '/pages/device/detail?id=' + id });
  },

  goLogin() {
    wx.switchTab({ url: '/pages/mine/index' });
  }
});
