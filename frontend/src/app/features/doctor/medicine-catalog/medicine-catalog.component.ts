import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { DrugDto } from '../../../core/models/drug.model';
import { DrugService } from '../../../core/services/drug.service';
import { OrderService } from '../../../core/services/order.service';
import { ToastService } from '../../../core/services/toast.service';
import { extractApiError } from '../../../core/utils/error.util';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';

@Component({
  selector: 'app-medicine-catalog',
  standalone: true,
  imports: [FormsModule, RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  templateUrl: './medicine-catalog.component.html',
  styleUrl: './medicine-catalog.component.css',
})
export class MedicineCatalogComponent implements OnInit {
  private readonly drugService = inject(DrugService);
  readonly orderService = inject(OrderService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly drugs = signal<DrugDto[]>([]);
  readonly addingId = signal<number | null>(null);
  private readonly quantities = new Map<number, number>();

  searchTerm = '';

  ngOnInit(): void {
    this.loadAll();
  }

  loadAll(): void {
    this.loading.set(true);
    this.drugService.getAll().subscribe({
      next: (list) => {
        this.drugs.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Failed to load medicines.'));
      },
    });
  }

  onSearch(): void {
    if (!this.searchTerm.trim()) {
      this.loadAll();
      return;
    }
    this.loading.set(true);
    this.drugService.search(this.searchTerm).subscribe({
      next: (list) => {
        this.drugs.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Search failed.'));
      },
    });
  }

  resetSearch(): void {
    this.searchTerm = '';
    this.loadAll();
  }

  canOrder(drug: DrugDto): boolean {
    return drug.isAvailable && !drug.isExpired && drug.quantity > 0;
  }

  getQty(drugId: number): number {
    return this.quantities.get(drugId) ?? 1;
  }

  setQty(drugId: number, val: number): void {
    const qty = Math.max(1, Math.min(1000, Number(val) || 1));
    this.quantities.set(drugId, qty);
  }

  addToCart(drug: DrugDto): void {
    const quantity = this.getQty(drug.drugId);
    this.addingId.set(drug.drugId);
    this.orderService.addToCart({ drugId: drug.drugId, quantity }).subscribe({
      next: () => {
        this.addingId.set(null);
        this.toast.success(`Added ${quantity} Ã— ${drug.drugName} to cart.`);
      },
      error: (err) => {
        this.addingId.set(null);
        this.toast.error(extractApiError(err, 'Could not add medicine to cart.'));
      },
    });
  }
}
