const { get, post } = require('../../utils/request');
const fmt = require('../../utils/format');

Page({
  data: {
    id: 0,
    loading: true,
    error: '',
    detail: null,
    submitting: false
  },

  onLoad(options) {
    const id = parseInt(options.id, 10) || 0;
    this.setData({ id });

    if (id > 0) {
      this.load();
    } else {
      this.setData({ loading: false, error: '缺少报警编号，请从报警列表进入' });
    }
  },

  onPullDownRefresh() {
    if (this.data.id > 0) {
      this.load();
    } else {
      wx.stopPullDownRefresh();
    }
  },

  load() {
    this.setData({ loading: true, error: '' });

    return get('/api/Mini/alarm/' + this.data.id)
      .then(d => {
        if (!d) {
          this.setData({ loading: false, error: '报警不存在，或没有查看权限' });
          wx.stopPullDownRefresh();
          return;
        }

        const digits = d.decimalDigits === undefined || d.decimalDigits === null ? 1 : d.decimalDigits;
        const unit = d.unit || '';

        this.setData({
          loading: false,
          detail: {
            id: d.id,
            deviceId: d.deviceId,
            deviceName: d.deviceName || '--',
            deviceNo: d.deviceNo || '',
            areaName: d.areaName || '',
            typeName: d.typeName || '--',
            valueText: fmt.num(d.alarmValue, digits) + (unit ? ' ' + unit : ''),
            rangeText: (d.minValue === null || d.minValue === undefined ? '—' : fmt.num(d.minValue, digits))
                     + ' ~ '
                     + (d.maxValue === null || d.maxValue === undefined ? '—' : fmt.num(d.maxValue, digits))
                     + (unit ? ' ' + unit : ''),
            content: d.content || '',
            alarmTime: fmt.fullTime(d.alarmTime),
            levelText: fmt.levelText(d.alarmLevel),
            levelClass: fmt.levelClass(d.alarmLevel),
            status: d.status,
            statusText: fmt.statusText(d.status),
            statusClass: fmt.statusClass(d.status),
            handleUserName: d.handleUserName || '',
            handleTime: d.handleTime ? fmt.fullTime(d.handleTime) : '',
            handleRemark: d.handleRemark || ''
          }
        });

        wx.stopPullDownRefresh();
      })
      .catch(err => {
        this.setData({ loading: false, error: (err && err.message) || '加载失败' });
        wx.stopPullDownRefresh();
      });
  },

  /** 处理报警（标记已处理 / 忽略） */
  onHandle(e) {
    const status = parseInt(e.currentTarget.dataset.status, 10);
    const actionText = status === 1 ? '标记为已处理' : '忽略';

    wx.showModal({
      title: '确认操作',
      content: '确定将该报警' + actionText + '吗？',
      editable: true,
      placeholderText: '处理说明（可选）',
      success: (res) => {
        if (!res.confirm) return;

        this.setData({ submitting: true });

        post('/api/Mini/alarm/handle', {
          alarmId: this.data.id,
          status,
          remark: res.content || ''
        }).then(() => {
          this.setData({ submitting: false });
          wx.showToast({ title: '已处理', icon: 'success' });
          this.load();
          getApp().updateAlarmBadge();
        }).catch(err => {
          this.setData({ submitting: false });
          wx.showToast({ title: err.message || '操作失败', icon: 'none' });
        });
      }
    });
  },

  /** 跳到设备详情看实时数据和曲线 */
  onGoDevice() {
    if (!this.data.detail) return;
    wx.navigateTo({ url: '/pages/device/detail?id=' + this.data.detail.deviceId });
  }
});
