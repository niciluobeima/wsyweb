const { get, post } = require('../../utils/request');
const fmt = require('../../utils/format');

Page({
  data: {
    loading: true,
    status: '0',          // '0' 未处理（默认，先看待办）/ '1' 已处理 / '2' 已忽略 / '3' 已恢复（系统自动）/ '' 全部
    tabs: [
      { label: '待处理', value: '0' },
      { label: '已处理', value: '1' },
      { label: '已恢复', value: '3' },
      { label: '已忽略', value: '2' },
      { label: '全部', value: '' }
    ],
    list: [],
    pageIndex: 1,
    hasMore: false,
    total: 0
  },

  onShow() {
    const app = getApp();
    if (app.isLoggedIn()) app.updateAlarmBadge();
    this.setData({ pageIndex: 1, list: [] });
    this.load(true);
  },

  onPullDownRefresh() {
    this.setData({ pageIndex: 1, list: [] });
    this.load(true).then(() => wx.stopPullDownRefresh());
  },

  onReachBottom() {
    if (this.data.hasMore && !this.data.loading) {
      this.load(false);
    }
  },

  onSwitchTab(e) {
    const status = e.currentTarget.dataset.value;
    this.setData({ status, pageIndex: 1, list: [] });
    this.load(true);
  },

  load(reset) {
    const app = getApp();
    if (!app.isLoggedIn()) {
      this.setData({ loading: false });
      return Promise.resolve();
    }

    this.setData({ loading: true });

    const params = { pageIndex: this.data.pageIndex, pageSize: 20 };
    if (this.data.status !== '') params.status = this.data.status;

    return get('/api/Mini/alarms', params)
      .then(data => {
        const items = (data.items || []).map(item => ({
          id: item.id,
          deviceName: item.deviceName,
          deviceNo: item.deviceNo,
          areaName: item.areaName,
          typeName: item.typeName,
          content: item.content,
          alarmTime: fmt.fullTime(item.alarmTime),
          status: item.status,
          statusText: fmt.statusText(item.status),
          statusClass: fmt.statusClass(item.status),
          levelText: fmt.levelText(item.alarmLevel),
          levelClass: fmt.levelClass(item.alarmLevel),
          handleUserName: item.handleUserName,
          handleRemark: item.handleRemark
        }));

        this.setData({
          list: reset ? items : this.data.list.concat(items),
          total: data.total,
          hasMore: data.hasMore,
          pageIndex: this.data.pageIndex + 1,
          loading: false
        });
      })
      .catch(err => {
        this.setData({ loading: false });
        wx.showToast({ title: err.message || '加载失败', icon: 'none' });
      });
  },

  /** 点卡片进详情（按钮用 catchtap，不会冒泡到这里） */
  onOpenDetail(e) {
    const id = e.currentTarget.dataset.id;
    if (!id) return;
    wx.navigateTo({ url: '/pages/alarm/detail?id=' + id });
  },

  /** 处理报警：status 1=已处理 2=忽略 */
  onHandle(e) {
    const id = e.currentTarget.dataset.id;
    const status = parseInt(e.currentTarget.dataset.status, 10);
    const actionText = status === 1 ? '标记为已处理' : '忽略';

    wx.showModal({
      title: '确认操作',
      content: '确定将该报警' + actionText + '吗？',
      editable: true,
      placeholderText: '处理说明（可选）',
      success: (res) => {
        if (!res.confirm) return;

        post('/api/Mini/alarm/handle', {
          alarmId: id,
          status,
          remark: res.content || ''
        }).then(() => {
          wx.showToast({ title: '已处理', icon: 'success' });
          this.setData({ pageIndex: 1, list: [] });
          this.load(true);
          // 处理掉一条，角标要跟着减
          getApp().updateAlarmBadge();
        }).catch(err => {
          wx.showToast({ title: err.message || '操作失败', icon: 'none' });
        });
      }
    });
  }
});
