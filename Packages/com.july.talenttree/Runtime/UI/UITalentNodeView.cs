using UnityEngine;
using UnityEngine.EventSystems;

namespace July.TalentTree.UI
{
    public abstract class UITalentNodeView : MonoBehaviour,
        IInitializePotentialDragHandler,
        IPointerDownHandler,
        IPointerClickHandler,
        IPointerEnterHandler,
        IPointerExitHandler,
        IBeginDragHandler,
        IDragHandler,
        IEndDragHandler,
        IScrollHandler
    {
        private UITalentGraphCanvas _owner;

        public int NodeId { get; private set; }
        public string VisualKey { get; private set; }

        public abstract void OnRender(in TalentNodeViewContext ctx);

        protected virtual void OnRecycle()
        {
        }

        internal void BindCanvas(UITalentGraphCanvas owner, int nodeId, string visualKey)
        {
            _owner = owner;
            NodeId = nodeId;
            VisualKey = visualKey ?? string.Empty;
        }

        internal void UnbindCanvas()
        {
            _owner = null;
            NodeId = 0;
            OnRecycle();
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            if (_owner != null)
                _owner.HandleInitializePotentialDrag(eventData);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_owner != null)
                _owner.HandlePointerDown(eventData);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_owner != null)
                _owner.HandleNodePointerClick(NodeId, eventData);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_owner != null)
                _owner.HandleNodePointerEnter(NodeId);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (_owner != null)
                _owner.HandleNodePointerExit(NodeId);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (_owner != null)
                _owner.HandleBeginDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_owner != null)
                _owner.HandleDrag(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_owner != null)
                _owner.HandleEndDrag(eventData);
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (_owner != null)
                _owner.HandleScroll(eventData);
        }
    }
}
