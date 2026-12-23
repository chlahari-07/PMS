import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { DrugDto } from '../../../core/models/drug.model';
import { DrugService } from '../../../core/services/drug.service';
import { OrderService } from '../../../core/services/order.service';
import { ToastService } from '../../../core/services/toast.service';
import { extractApiError } from '../../../core/utils/error.util';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';

@Component({
  selector: 'app-medicine-detail',
  standalone: true,
  imports: [FormsModule, RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  templateUrl: './medicine-detail.component.html',
  styleUrl: './medicine-detail.component.css',
})
export class MedicineDetailComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly drugService = inject(DrugService);
  private readonly orderService = inject(OrderService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly adding = signal(false);
  readonly errorMsg = signal<string | null>(null);
  readonly drug = signal<DrugDto | null>(null);
  quantity = 1;

  ngOnInit(): void {
    const id = Number(this.route.snapshot.paramMap.get('id'));
    if (!id) {
      this.errorMsg.set('Invalid medicine ID.');
      this.loading.set(false);
      return;
    }

    this.drugService.getById(id).subscribe({
      next: (d) => {
        this.drug.set(d);
        this.loading.set(false);
      },
      error: (err) => {
        this.errorMsg.set(extractApiError(err, 'Medicine not found.'));
        this.loading.set(false);
      },
    });
  }

  addToCart(drug: DrugDto): void {
    this.adding.set(true);
    this.orderService.addToCart({ drugId: drug.drugId, quantity: Math.max(1, this.quantity) }).subscribe({
      next: () => {
        this.adding.set(false);
        this.toast.success(`Added ${this.quantity} Ã— ${drug.drugName} to cart.`);
      },
      error: (err) => {
        this.adding.set(false);
        this.toast.error(extractApiError(err, 'Failed to add to cart.'));
      },
    });
  }
}
