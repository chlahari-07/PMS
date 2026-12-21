import { Component, computed, input } from '@angular/core';

@Component({
  selector: 'app-status-badge',
  standalone: true,
  template: `<span class="badge {{ badgeClass() }}">{{ status() }}</span>`,
})
export class StatusBadgeComponent {
  readonly status = input.required<string>();

  readonly badgeClass = computed(() => {
    const val = (this.status() || '').toLowerCase();
    if (['successful', 'verified', 'pickedup', 'picked up', 'available', 'active', 'ready', 'healthy'].includes(val)) {
      return 'badge-success';
    }
    if (['pending', 'low stock', 'cart'].includes(val)) {
      return 'badge-warning';
    }
    if (['failed', 'cancelled', 'expired', 'unavailable', 'inactive'].includes(val)) {
      return 'badge-danger';
    }
    return 'badge-neutral';
  });
}
