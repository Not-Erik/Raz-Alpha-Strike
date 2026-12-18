using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    // The pointer follows the screen-level surface while a virtualized source row can be recycled.
    internal sealed class ArmyDragSurface : MonoBehaviour, IDragHandler, IEndDragHandler
    {
        internal Action<PointerEventData> Move, End;
        public void OnDrag(PointerEventData eventData) => Move?.Invoke(eventData);
        public void OnEndDrag(PointerEventData eventData) => End?.Invoke(eventData);
    }

    internal sealed class ArmyDragHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler,
        IInitializePotentialDragHandler
    {
        private ArmyDragSurface surface;
        private Func<PointerEventData, bool> begin;
        private ScrollRect scroll;

        internal void Bind(ArmyDragSurface destination, Func<PointerEventData, bool> start)
        {
            surface = destination;
            begin = start;
            scroll = GetComponentInParent<ScrollRect>();
        }

        public void OnInitializePotentialDrag(PointerEventData eventData) =>
            scroll?.OnInitializePotentialDrag(eventData);

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && begin?.Invoke(eventData) == true)
            {
                eventData.eligibleForClick = false;
                eventData.pointerDrag = surface.gameObject;
                return;
            }
            scroll?.OnBeginDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData) => scroll?.OnDrag(eventData);
        public void OnEndDrag(PointerEventData eventData) => scroll?.OnEndDrag(eventData);
    }
}
